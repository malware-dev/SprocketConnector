using System;
using System.Collections.Generic;
using System.Diagnostics;
using Sandbox.ModAPI;
using SprocketConnector.Setup;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace SprocketConnector.Moving
{
    /// <summary>The docked pairs on the server and the work on them: each direction's record, presses, and items landing in a connector kept clear.</summary>
    /// <remarks>
    ///     Every locked pair has a record for each direction for as long as it stays locked. A tick steps only the work that has
    ///     something to do now, sharing a few searches of the conveyor network; the rest waits on the timetable until it is due,
    ///     or until something wakes it, and costs nothing meanwhile.
    /// </remarks>
    public class MoveJobs : INetwork
    {
        /// <summary>How many searches of the conveyor network the work may cost a tick, all together.</summary>
        public const int SearchesPerTick = 10;


        // How many ticks a lock is given for the game to set up both connectors' links to each other.
        const int LockTicks = 60;

        // How many ticks after the world starts lock events are taken as links the game makes again, whose conveyors are not
        // joined yet: their records wait until this is over.
        const int LoadTicks = 300;

        // How many ticks after the load window the presses saved with the world wait for their connectors to be linked again.
        const int ResumeTicks = 1800;

        // Over how many seconds the records' sweeps are spread, each at its own offset.
        const int SweepSpreadSeconds = 30;

        readonly Dictionary<Pair, DockedPair> _pairs = new Dictionary<Pair, DockedPair>();
        readonly List<DockedPair> _dropped = new List<DockedPair>();
        readonly HashSet<ConnectorBlock> _pendingLocks = new HashSet<ConnectorBlock>();    // locked, not yet seen linked to the other
        readonly List<ConnectorBlock> _linkedNow = new List<ConnectorBlock>();
        readonly Dictionary<long, KeepClearJob> _keepClear = new Dictionary<long, KeepClearJob>();
        readonly Dictionary<ConnectorBlock, int> _locking = new Dictionary<ConnectorBlock, int>();
        readonly Dictionary<MyDefinitionId, ItemKind> _kinds = new Dictionary<MyDefinitionId, ItemKind>();
        readonly List<ConnectorBlock> _locked = new List<ConnectorBlock>();
        readonly List<SavedMove> _resumed = new List<SavedMove>();    // presses under way as the world saved, taken up once it has loaded
        readonly HashSet<long> _unlockedSinceLoad = new HashSet<long>();    // while saved presses wait to be taken up
        readonly Func<MyDefinitionId, ItemKind> _kindOf;
        readonly Action<IJob> _due;
        readonly Action<MoveJob> _moved;
        readonly Action<ConnectorBlock, bool> _counted;
        readonly Rota _rota = new Rota();
        readonly Dictionary<IJob, Shift> _shifts = new Dictionary<IJob, Shift>();
        readonly List<IJob> _active = new List<IJob>();
        readonly HashSet<IJob> _isActive = new HashSet<IJob>();
        int _turn;
        int _ticks;
        int _sweepSpread;
        bool _hasPressed;
        bool _watchesFactions;

        /// <summary>Initializes the work, which may take <paramref name="millisecondsPerTick" /> of a tick after its first step; on the server only.</summary>
        public MoveJobs(double millisecondsPerTick)
        {
            MillisecondsPerTick = millisecondsPerTick;
            Walks = new ConstructWalks(Counts);
            _kindOf = KindOf;
            _due = Due;
            _moved = Moved;
            _counted = (connector, isUsedUp) =>
            {
                Counted?.Invoke(connector);
                // A total used up has gone from its list: every record on the connector plans again, as on any setup change.
                if (isUsedUp)
                    SetupChanged(connector);
            };
            _groupReleased = GroupReleased;
            _groupChanged = (group, grid, other) =>
            {
                _isGraphChanged = true;
                // Its record's listing no longer lists what the construct is: listed again as it next counts.
                Construct construct;
                if (_constructs.TryGetValue(group, out construct))
                    construct.Regrouped();
            };
        }

        /// <inheritdoc />
        public WorkCounts Counts { get; } = new WorkCounts();

        /// <inheritdoc />
        public ConstructWalks Walks { get; }

        /// <inheritdoc />
        public TankFlows Tanks { get; } = new TankFlows();

        /// <summary>Raised as a transfer counts down a connector's totals, so every player is told.</summary>
        public event Action<ConnectorBlock> Counted;

        /// <summary>Whether a press was ever made or saved presses wait to be taken up: what the world's save must have a carrier for.</summary>
        public bool HasMoves => _hasPressed || _resumed.Count > 0;

        /// <summary>How many milliseconds of a tick the work may take, all together, after its first step.</summary>
        public double MillisecondsPerTick { get; set; }

        /// <summary>How many connector pairs are locked to each other.</summary>
        public int DockedPairs => _pairs.Count;

        /// <summary>Returns how many locked pairs are exchanging now, in either direction.</summary>
        /// <remarks>A pass over every locked pair.</remarks>
        public int ExchangingPairs()
        {
            var exchanging = 0;
            foreach (var pair in _pairs.Values)
            {
                if (pair.A.IsExchanging)
                    exchanging++;
            }

            return exchanging;
        }

        // Has job stepped from the next tick on, as it has work sooner than it last said.
        void Due(IJob job)
        {
            Shift shift;
            if (!_shifts.TryGetValue(job, out shift) || _isActive.Contains(job))
                return;
            _rota.Leave(shift);
            _active.Add(job);
            _isActive.Add(job);
        }

        // Puts job, stepped but not due now, on the timetable for when it next is; one due never waits until woken.
        void Schedule(IJob job, TimeSpan now)
        {
            Shift shift;
            if (!_shifts.TryGetValue(job, out shift))
                return;
            var due = job.DueAt;
            if (due == TimeSpan.MaxValue)
                return;
            var ticks = (int)Math.Ceiling((due - now).TotalSeconds * 60);
            _rota.At(shift, _ticks + Math.Max(1, ticks));
        }

        // Takes job off the timetable and out of the steps for good.
        void Forget(IJob job)
        {
            Shift shift;
            if (_shifts.TryGetValue(job, out shift))
            {
                _rota.Leave(shift);
                _shifts.Remove(job);
            }

            if (!_isActive.Remove(job))
                return;
            var index = _active.IndexOf(job);
            _active.RemoveAt(index);
            if (index < _turn)
                _turn--;
        }

        void Register(IJob job)
        {
            _shifts[job] = new Shift(() => Due(job));
            Due(job);
        }

        /// <summary>Runs the work for a tick: what the timetable has due, then a step each in turn for the work that has something to do.</summary>
        public void Update()
        {
            // Watched from the first tick: the factions may not be ready as the session loads.
            if (!_watchesFactions)
            {
                _watchesFactions = true;
                MyAPIGateway.Session.Factions.FactionStateChanged += FactionsChanged;
            }

            _ticks++;
            // Once a second through the resume window, as the game links docked pairs again over the first ticks.
            if (_resumed.Count > 0 && _ticks >= LoadTicks && (_ticks - LoadTicks) % 60 == 0)
                Resume(_ticks + 60 > LoadTicks + ResumeTicks);
            if (_locking.Count > 0)
                MatchLocks();
            if (_pendingLocks.Count > 0 && _ticks % 60 == 0)
                ListLateLinks();
            _rota.Run(_ticks);
            if (_active.Count == 0)
                return;
            var now = Now;
            // A step each in turn, from where the last tick stopped, until the searches or the tick's time are spent or no job
            // spends any. Work not due now goes back on the timetable.
            var searches = SearchesPerTick;
            var idle = 0;
            var until = Stopwatch.GetTimestamp() + (long)(MillisecondsPerTick * Stopwatch.Frequency / 1000);
            var isFirst = true;
            while (searches > 0 && _active.Count > 0 && idle < _active.Count && (isFirst || Stopwatch.GetTimestamp() < until))
            {
                isFirst = false;
                if (_turn >= _active.Count)
                    _turn = 0;
                var job = _active[_turn];
                if (Step(job, now))
                {
                    searches--;
                    idle = 0;
                }
                else
                    idle++;

                if (_turn < _active.Count && _active[_turn] == job && job.DueAt > now)
                {
                    _active.RemoveAt(_turn);
                    _isActive.Remove(job);
                    Schedule(job, now);
                    // Its idle turn no longer counts, as it is gone from the round.
                    if (idle > 0)
                        idle--;
                    continue;
                }

                _turn++;
            }

            // Stopped with work left: the budget or the searches ran out.
            if (_active.Count > 0 && idle < _active.Count)
                Counts.Limited++;
        }

        // A step that throws has its job rest, logged, rather than taking the server down with it every tick.
        bool Step(IJob job, TimeSpan now)
        {
            Counts.Steps++;
            var started = Stopwatch.GetTimestamp();
            try
            {
                return job.Step(now);
            }
            catch (Exception failure)
            {
                MyLog.Default.WriteLineAndConsole("SprocketConnector: a move failed and rests: " + failure);
                job.Fail(now);
                return false;
            }
            finally
            {
                Counts.LongestStepTicks = Math.Max(Counts.LongestStepTicks, Stopwatch.GetTimestamp() - started);
                // Only a step, or the few changes that look for themselves, can start or stop a record exchanging.
                (job as MoveJob)?.LookExchanging();
            }
        }

        // The record of the locked pair of a and b, made where there is none; nothing is done before notBefore.
        DockedPair Dock(ConnectorBlock a, ConnectorBlock b, TimeSpan notBefore)
        {
            var key = Pair.Either(a.Block.EntityId, b.Block.EntityId);
            DockedPair pair;
            if (_pairs.TryGetValue(key, out pair))
                return pair;
            pair = new DockedPair(a, b, new PairCache());
            pair.AToB = NewRecord(pair, a, b, notBefore);
            pair.BToA = NewRecord(pair, b, a, notBefore);
            pair.Check = new Shift(() => Check(pair));
            _pairs[key] = pair;
            _isGraphChanged = true;
            Check(pair);
            Register(pair.AToB);
            Register(pair.BToA);
            // Links the game makes again as the world loads are no docking.
            if (!pair.IsDropped && _ticks >= LoadTicks)
                PairDocked?.Invoke(pair);
            return pair;
        }

        MoveJob NewRecord(DockedPair pair, ConnectorBlock from, ConnectorBlock to, TimeSpan notBefore)
        {
            // Each record sweeps at its own offset, so idle records never all count in one tick.
            _sweepSpread = (_sweepSpread + 7) % (SweepSpreadSeconds * 10);
            var record = new MoveJob(pair, from, to, this, _kindOf, _counted, _moved, _due, TimeSpan.FromSeconds(_sweepSpread / 10.0), notBefore);
            record.Exchanged += done => Exchanged?.Invoke(done);
            record.ExchangingChanged += PairExchanging;
            return record;
        }

        /// <summary>Raised as a connector starts or stops exchanging, in either direction of its pair.</summary>
        public event Action<ConnectorBlock> ExchangingChanged;

        // A connector exchanges while either direction of its pair does; an unlocked pair's connectors no longer do.
        void PairExchanging(MoveJob record)
        {
            var pair = record.Pair;
            var isExchanging = !pair.IsDropped && ((pair.AToB?.IsExchanging ?? false) || (pair.BToA?.IsExchanging ?? false));
            SetExchanging(pair.A, isExchanging);
            SetExchanging(pair.B, isExchanging);
        }

        void SetExchanging(ConnectorBlock connector, bool isExchanging)
        {
            if (connector.IsExchanging == isExchanging)
                return;
            connector.IsExchanging = isExchanging;
            ExchangingChanged?.Invoke(connector);
        }

        /// <summary>Raised as two connectors lock and their pair is made; not for links the game makes again as the world loads.</summary>
        public event Action<DockedPair> PairDocked;

        /// <summary>Raised as a pair unlocks and its records are let go.</summary>
        public event Action<DockedPair> PairUndocked;

        /// <summary>Raised as a direction of a pair has moved what its plan held, having moved something.</summary>
        public event Action<MoveJob> Exchanged;


        // The pair's own look, once in a hundred ticks: dropped once unlocked, and its records planned again as trading or one
        // construct changes, which raise nothing a mod sees.
        void Check(DockedPair pair)
        {
            // Guarded: reading the trading setting, a terminal property, may throw on a modded connector.
            try
            {
                if (!pair.IsLocked)
                {
                    Drop(pair);
                    return;
                }

                if (pair.LookAgain())
                {
                    _isGraphChanged = true;
                    // What the game refused meanwhile was about conveyors not joined: forgotten.
                    pair.Cache.ForgetRefusals();
                    pair.AToB?.Replan();
                    pair.BToA?.Replan();
                }
            }
            catch (Exception failure)
            {
                MyLog.Default.WriteLineAndConsole("SprocketConnector: a docked pair could not be read: " + failure);
            }

            if (!pair.IsDropped)
                _rota.At(pair.Check, _ticks + Rota.Places);
        }

        /// <inheritdoc />
        /// <remarks>Looked at on the next tick, never in the middle of the step that found it.</remarks>
        public void Unlinked(DockedPair pair)
        {
            if (pair.Check != null && !pair.IsDropped)
                _rota.At(pair.Check, _ticks + 1);
        }

        // Lets go of the pair and its records, as it unlocked.
        void Drop(DockedPair pair)
        {
            if (!_pairs.Remove(Pair.Either(pair.A.Block.EntityId, pair.B.Block.EntityId)))
                return;
            pair.IsDropped = true;
            _rota.Leave(pair.Check);
            foreach (var record in new[] { pair.AToB, pair.BToA })
            {
                record.Drop();
                Forget(record);
            }

            pair.Cache.Close();
            _isGraphChanged = true;
            ForgetUnusedConstructs();
            PairUndocked?.Invoke(pair);
        }

        // The pair's record of the direction from from to to, or null where the two are not a pair.
        MoveJob RecordOf(ConnectorBlock from, ConnectorBlock to)
        {
            DockedPair pair;
            if (!_pairs.TryGetValue(Pair.Either(from.Block.EntityId, to.Block.EntityId), out pair))
                return null;
            return pair.A == from ? pair.AToB : pair.BToA;
        }

        /// <summary>Carries out a press: what <paramref name="from" />'s offers and <paramref name="to" />'s requests allow moves from the construct of the one to the other's, whatever Automatic says.</summary>
        /// <returns>The record now carrying the press out, or null where the two are not a locked pair.</returns>
        public MoveJob Press(ConnectorBlock from, ConnectorBlock to)
        {
            var record = RecordOf(from, to);
            if (record == null)
            {
                // Locked but not matched yet, as a press in the second after docking: the pair is made now.
                if (Docked(from) != to || to.Block.OtherConnector != from.Block)
                    return null;
                Dock(from, to, TimeSpan.Zero);
                record = RecordOf(from, to);
                if (record == null)
                    return null;
            }

            record.Press();
            _hasPressed = true;
            Resumed(from.Block.EntityId, to.Block.EntityId);
            return record;
        }

        /// <summary>Notes that <paramref name="connector" /> has locked or unlocked; a lock makes the pair's records once both connectors see each other.</summary>
        /// <remarks>The game raises this before it links the two connectors to each other, so the pair is matched over the next ticks.</remarks>
        public void LockChanged(ConnectorBlock connector)
        {
            // The game sets the lock flag before raising this (its sources, 2026-11-21): unlocked now is an unlock, undone at once,
            // so a lock that follows soon after starts afresh.
            if (connector.Block.Status != Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected)
                Undocked(connector);
            _locking[connector] = LockTicks;
            // Locked, Throw out no longer empties it: a lock ends any rest of the connector's Keep clear job, keeping its refusals,
            // as the conveyors did not change. Not for links the game makes again as the world loads, nor an empty connector.
            if (_ticks >= LoadTicks && connector.Block.Status == Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected && connector.KeepsClear
                && (connector.Block.GetInventory(0)?.ItemCount ?? 0) > 0)
                KeepClear(connector, endsRest: true);
        }

        void Undocked(ConnectorBlock connector)
        {
            var id = connector.Block.EntityId;
            // Only after the load window: as the world loads, the game may report a connector unlocked before linking it again.
            if (_resumed.Count > 0 && _ticks >= LoadTicks)
                _unlockedSinceLoad.Add(id);
            _dropped.Clear();
            foreach (var pair in _pairs.Values)
            {
                if (pair.Has(connector))
                    _dropped.Add(pair);
            }

            foreach (var pair in _dropped)
                Drop(pair);
            _dropped.Clear();
        }

        // Locks noted over the last ticks: once both connectors see each other, the pair's records. Links the game makes again as
        // the world loads wait for the load window to end, as their conveyors are not joined yet.
        void MatchLocks()
        {
            _locked.Clear();
            _locked.AddRange(_locking.Keys);
            foreach (var connector in _locked)
            {
                var other = connector.Block.MarkedForClose ? null : Docked(connector);
                if (other != null && other.Block.OtherConnector == connector.Block)
                {
                    _locking.Remove(connector);
                    _locking.Remove(other);
                    var notBefore = _ticks < LoadTicks ? Now + TimeSpan.FromSeconds((LoadTicks - _ticks) / 60.0) : TimeSpan.Zero;
                    // Guarded as a step is: the pair's first look reads the trading setting and the grid groups.
                    try
                    {
                        Dock(connector, other, notBefore);
                    }
                    catch (Exception failure)
                    {
                        MyLog.Default.WriteLineAndConsole("SprocketConnector: a docked pair could not be made: " + failure);
                    }

                    continue;
                }

                // Taken off already, as the partner of one matched before it this tick.
                int ticks;
                if (!_locking.TryGetValue(connector, out ticks))
                    continue;
                var left = ticks - 1;
                if (left <= 0 || connector.Block.MarkedForClose)
                {
                    _locking.Remove(connector);
                    // Locked but not linked in time, as the game may do late on a large world: looked at once a second until it links.
                    if (!connector.Block.MarkedForClose && connector.Block.Status == Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected)
                        _pendingLocks.Add(connector);
                }
                else
                    _locking[connector] = left;
            }

            _locked.Clear();
        }

        // Locks the game linked only after their lock was noted: a pair once both see each other, or forgotten once unlocked.
        void ListLateLinks()
        {
            _linkedNow.Clear();
            foreach (var connector in _pendingLocks)
            {
                if (connector.Block.MarkedForClose || connector.Block.Status != Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected)
                {
                    _linkedNow.Add(connector);
                    continue;
                }

                var other = Docked(connector);
                if (other == null || other.Block.OtherConnector != connector.Block)
                    continue;
                _linkedNow.Add(connector);
                Dock(connector, other, _ticks < LoadTicks ? Now + TimeSpan.FromSeconds((LoadTicks - _ticks) / 60.0) : TimeSpan.Zero);
            }

            foreach (var connector in _linkedNow)
                _pendingLocks.Remove(connector);
            _linkedNow.Clear();
        }

        /// <summary>Has every record of <paramref name="connector" />, and of every connector sharing its lists, plan again from them as they now are, and clears it if it is now set to keep clear.</summary>
        public void SetupChanged(ConnectorBlock connector)
        {
            // What the lists allow has changed: the loops are worked out again.
            _isGraphChanged = true;
            var lists = connector.Setup;
            foreach (var pair in _pairs.Values)
            {
                if (!pair.Has(connector) && pair.A.Setup != lists && pair.B.Setup != lists)
                    continue;
                pair.AToB.Replan();
                pair.BToA.Replan();
            }

            KeepClearJob keepClear;
            if (connector.KeepsClear)
                KeepClear(connector, true);
            // Switched off while idle, the job never steps again to let go of the grids it watches: it does here.
            else if (_keepClear.TryGetValue(connector.Block.EntityId, out keepClear))
                keepClear.Release();
        }

        /// <summary>Moves whatever is in <paramref name="connector" />, set to keep clear, on into its construct; its inventories are listed again where <paramref name="isChanged" />, and any rest ends where <paramref name="endsRest" />.</summary>
        public void KeepClear(ConnectorBlock connector, bool isChanged = false, bool endsRest = false)
        {
            KeepClearJob job;
            var id = connector.Block.EntityId;
            if (_keepClear.TryGetValue(id, out job))
            {
                // A job that failed starts again only on a setup change, not on every item landing or lock.
                if (job.HasFailed && !isChanged)
                    return;
                job.Wake(isChanged);
                if (endsRest)
                    job.EndRest(false);
                return;
            }

            job = new KeepClearJob(connector, _kindOf, _due, Walks, Counts);
            // As the world loads its conveyors are not joined yet, and every move would be refused for a minute: it waits first.
            if (_ticks < LoadTicks)
                job.WaitUntil(Now + TimeSpan.FromSeconds(5));
            _keepClear[id] = job;
            Register(job);
        }

        /// <summary>Forgets <paramref name="connector" />, closing: its work ends, and what it watches is let go.</summary>
        public void Closed(ConnectorBlock connector)
        {
            KeepClearJob job;
            if (_keepClear.TryGetValue(connector.Block.EntityId, out job))
            {
                job.Close();
                _keepClear.Remove(connector.Block.EntityId);
                Forget(job);
            }

            // As on undocking: the game may raise no unlock for a connector that goes with its grid.
            _locking.Remove(connector);
            _pendingLocks.Remove(connector);
            Undocked(connector);
        }

        /// <summary>Stops all work and lets go of what it watches.</summary>
        public void Close()
        {
            if (_watchesFactions)
                MyAPIGateway.Session.Factions.FactionStateChanged -= FactionsChanged;
            foreach (var pair in _pairs.Values)
                pair.Cache.Close();
            foreach (var job in _keepClear.Values)
                job.Close();
            foreach (var group in _constructs.Keys)
            {
                group.OnReleased -= _groupReleased;
                group.OnGridAdded -= _groupChanged;
                group.OnGridRemoved -= _groupChanged;
            }

            _pairs.Clear();
            _keepClear.Clear();
            _constructs.Clear();
            _alone.Clear();
            _looped.Clear();
            _directions.Clear();
            _arrows.Clear();
            _regrouped.Clear();
            _pendingLocks.Clear();
            _locking.Clear();
            _shifts.Clear();
            _active.Clear();
            _isActive.Clear();
            _isGraphChanged = true;
        }

        // A transfer moved something: every automatic record taking from the construct it delivered into may have something to
        // move now, as ship B unloading steel at a station tops up ship A waiting there; and every automatic record filling the
        // construct it took from, whose stock levels counted what was promised out as still held. Woken, each normalizes at most
        // once a second.
        void Moved(MoveJob by)
        {
            var into = by.ToConstruct;
            var from = by.FromConstruct;
            // Never the record's own partner, nor a record between the same two constructs by another pair: the two would wake
            // each other on every transfer.
            if (into != null)
            {
                foreach (var record in into.Giving)
                {
                    if (record != by.Partner && record.ToConstruct != from && record.IsAutomatic)
                        record.Wake();
                }
            }

            if (from != null)
            {
                foreach (var record in from.Taking)
                {
                    if (record != by.Partner && record.FromConstruct != into && record.IsAutomatic)
                        record.Wake();
                }
            }
        }

        // How seldom a construct's records are woken for promises let go there.
        static readonly TimeSpan FreedGap = TimeSpan.FromSeconds(30);

        /// <inheritdoc />
        /// <remarks>As a transfer does: what was promised to a full ship is free for the others, within the second.</remarks>
        public void Freed(MoveJob move)
        {
            var from = move.FromConstruct;
            if (from == null)
                return;
            // At most once a sweep period a construct: two full ships at one station would otherwise wake each other without end.
            var now = Now;
            if (from.FreedAt != TimeSpan.Zero && now - from.FreedAt < FreedGap)
                return;
            from.FreedAt = now;
            foreach (var other in from.Giving)
            {
                if (other != move && other != move.Partner && other.IsAutomatic)
                    other.Wake();
            }

            // And the records putting into the construct it was to deliver to, whose requests its promise in held down.
            if (move.ToConstruct == null)
                return;
            foreach (var other in move.ToConstruct.Taking)
            {
                if (other != move && other != move.Partner && other.IsAutomatic)
                    other.Wake();
            }
        }

        readonly Dictionary<IMyGridGroupData, Construct> _constructs = new Dictionary<IMyGridGroupData, Construct>();
        readonly Dictionary<IMyCubeGrid, Construct> _alone = new Dictionary<IMyCubeGrid, Construct>();    // records of grids with no group, closing
        readonly Action<IMyGridGroupData> _groupReleased;
        readonly Action<IMyGridGroupData, IMyCubeGrid, IMyGridGroupData> _groupChanged;
        readonly List<MoveJob> _regrouped = new List<MoveJob>();
        readonly HashSet<IMyGridGroupData> _docked = new HashSet<IMyGridGroupData>();
        readonly List<IMyGridGroupData> _unused = new List<IMyGridGroupData>();
        readonly List<IMyCubeGrid> _gone = new List<IMyCubeGrid>();

        /// <inheritdoc />
        public Construct ConstructOf(ConnectorBlock connector)
        {
            var group = MyAPIGateway.GridGroups.GetGridGroup(GridLinkTypeEnum.Mechanical, connector.Block.CubeGrid);
            // A grid closing may have no group left: a record of its own, by its grid, kept until the grid goes.
            if (group == null)
            {
                Construct alone;
                if (!_alone.TryGetValue(connector.Block.CubeGrid, out alone))
                    _alone[connector.Block.CubeGrid] = alone = new Construct(null);
                return alone;
            }

            Construct construct;
            if (_constructs.TryGetValue(group, out construct))
                return construct;
            construct = new Construct(group);
            _constructs[group] = construct;
            // The game pools its groups: a group let go may come back as another construct's, so its record goes with it, and
            // the records on it attach to a new one as they next normalize.
            group.OnReleased += _groupReleased;
            // Grids joining or leaving it change which constructs the docked pairs join: the loops are worked out again.
            group.OnGridAdded += _groupChanged;
            group.OnGridRemoved += _groupChanged;
            return construct;
        }

        void GroupReleased(IMyGridGroupData group)
        {
            group.OnReleased -= _groupReleased;
            group.OnGridAdded -= _groupChanged;
            group.OnGridRemoved -= _groupChanged;
            Construct construct;
            if (_constructs.TryGetValue(group, out construct))
            {
                _constructs.Remove(group);
                // Its records let go of what they promised on it and plan again, on the records of their constructs as now grouped,
                // so nothing promised on the old record is promised again on the new.
                _regrouped.Clear();
                _regrouped.AddRange(construct.Giving);
                _regrouped.AddRange(construct.Taking);
                foreach (var record in _regrouped)
                {
                    record.Detach();
                    record.Replan();
                }

                _regrouped.Clear();
            }

            _isGraphChanged = true;
        }

        /// <inheritdoc />
        public void Regrouped() => _isGraphChanged = true;

        // Records no record uses and no docked pair stands on go, with the game's group they watch; records of grids with no
        // group go once their grids are gone. On a pair's dropping only.
        void ForgetUnusedConstructs()
        {
            _docked.Clear();
            foreach (var pair in _pairs.Values)
            {
                _docked.Add(MyAPIGateway.GridGroups.GetGridGroup(GridLinkTypeEnum.Mechanical, pair.A.Block.CubeGrid));
                _docked.Add(MyAPIGateway.GridGroups.GetGridGroup(GridLinkTypeEnum.Mechanical, pair.B.Block.CubeGrid));
            }

            _unused.Clear();
            foreach (var construct in _constructs)
            {
                if (!construct.Value.IsUsed && !_docked.Contains(construct.Key))
                    _unused.Add(construct.Key);
            }

            foreach (var group in _unused)
            {
                group.OnReleased -= _groupReleased;
                group.OnGridAdded -= _groupChanged;
                group.OnGridRemoved -= _groupChanged;
                _constructs.Remove(group);
            }

            _unused.Clear();
            _docked.Clear();
            _gone.Clear();
            foreach (var alone in _alone)
            {
                if (alone.Key.MarkedForClose || alone.Key.Closed)
                    _gone.Add(alone.Key);
            }

            foreach (var grid in _gone)
                _alone.Remove(grid);
            _gone.Clear();
        }

        bool _isGraphChanged = true;
        readonly Dictionary<MyDefinitionId, HashSet<Pair>> _looped = new Dictionary<MyDefinitionId, HashSet<Pair>>();
        readonly List<Arrow> _directions = new List<Arrow>();
        readonly List<Arrow> _arrows = new List<Arrow>();
        readonly Stack<int> _search = new Stack<int>();
        readonly HashSet<int> _seen = new HashSet<int>();
        readonly List<List<int>> _next = new List<List<int>>();

        /// <inheritdoc />
        /// <remarks>
        ///     The network is every docked pair items may cross, both ways round, whether or not its records plan anything: each
        ///     an arrow from its giving connector's construct to the other's, for each type where the two connectors' lists allow
        ///     it, judged from the lists alone, so a press and a later press back can no more send a type round than an automatic
        ///     record. A type passes through a construct from the arrow coming in to one going on where the construct both wants
        ///     it below some stock and gives it above a lower one; one that settles passes nothing on. An arrow on a loop moves
        ///     nothing of the type: two connectors sending it to each other are the smallest loop. Worked out again for a type only
        ///     after the network changed: a pair docked, undocked or changing what it lets cross, a setup changed, or a
        ///     construct's grids regrouped.
        /// </remarks>
        public bool IsLooped(MoveJob move, MyDefinitionId what)
        {
            if (_isGraphChanged)
            {
                _isGraphChanged = false;
                _looped.Clear();
                Counts.NetworkListings++;
                ListDirections();
            }

            HashSet<Pair> looped;
            if (!_looped.TryGetValue(what, out looped))
            {
                Counts.LoopSearches++;
                looped = Loops(what);
                _looped[what] = looped;
            }

            return looped.Contains(new Pair(move.From.Connector.Block.EntityId, move.To.Connector.Block.EntityId));
        }

        // Every docked direction of what that lies on a loop, by its connectors: one it can reach again by following arrows that
        // pass the type on.
        HashSet<Pair> Loops(MyDefinitionId what)
        {
            var kind = _kindOf(what);
            var looped = new HashSet<Pair>();
            _arrows.Clear();
            foreach (var direction in _directions)
            {
                if (TransferRules.Allows(direction.From.Setup, direction.To.Setup, what, kind))
                    _arrows.Add(direction);
            }

            // Which arrows each passes the type on to, worked out once for the type, not at every step of every search.
            while (_next.Count < _arrows.Count)
                _next.Add(new List<int>());
            for (var at = 0; at < _arrows.Count; at++)
            {
                _next[at].Clear();
                for (var to = 0; to < _arrows.Count; to++)
                {
                    if (_arrows[to].FromConstruct == _arrows[at].ToConstruct && TransferRules.PassesOn(_arrows[at].To.Setup, _arrows[to].From.Setup, what, kind))
                        _next[at].Add(to);
                }
            }

            for (var start = 0; start < _arrows.Count; start++)
            {
                _seen.Clear();
                _search.Clear();
                _search.Push(start);
                var isLooped = false;
                while (_search.Count > 0 && !isLooped)
                {
                    foreach (var next in _next[_search.Pop()])
                    {
                        if (next == start)
                        {
                            isLooped = true;
                            break;
                        }

                        if (_seen.Add(next))
                            _search.Push(next);
                    }
                }

                if (isLooped)
                    looped.Add(new Pair(_arrows[start].From.Block.EntityId, _arrows[start].To.Block.EntityId));
            }

            return looped;
        }

        // Every docked direction an arrow may run along, with its constructs: listed once a network change, each type then
        // keeping those its lists allow.
        void ListDirections()
        {
            _directions.Clear();
            foreach (var pair in _pairs.Values)
            {
                // The game moves nothing across a trading connector, nor between connectors of one construct: no arrow.
                if (!pair.IsUsable || pair.A.Block.MarkedForClose || pair.B.Block.MarkedForClose)
                    continue;
                var a = ConstructOf(pair.A);
                var b = ConstructOf(pair.B);
                _directions.Add(new Arrow(pair.A, pair.B, a, b));
                _directions.Add(new Arrow(pair.B, pair.A, b, a));
            }
        }

        // A direction of a docked pair, with its constructs' records.
        struct Arrow
        {
            public readonly ConnectorBlock From;
            public readonly ConnectorBlock To;
            public readonly Construct FromConstruct;
            public readonly Construct ToConstruct;

            public Arrow(ConnectorBlock from, ConnectorBlock to, Construct fromConstruct, Construct toConstruct)
            {
                From = from;
                To = to;
                FromConstruct = fromConstruct;
                ToConstruct = toConstruct;
            }
        }

        /// <summary>The presses under way, as text to save with the world; empty if there are none.</summary>
        /// <remarks>The saved presses not taken up yet are kept in it, so a save as the world loads loses none.</remarks>
        public string Saved()
        {
            var moves = new List<SavedMove>();
            foreach (var pair in _pairs.Values)
            {
                foreach (var record in new[] { pair.AToB, pair.BToA })
                {
                    if (record.IsPressed)
                        moves.Add(new SavedMove(record.From.Connector.Block.EntityId, record.To.Connector.Block.EntityId));
                }
            }

            // One taken up already is among the presses under way, and is not saved twice; nor one whose docking is over.
            foreach (var saved in _resumed)
            {
                if (!_unlockedSinceLoad.Contains(saved.From) && !_unlockedSinceLoad.Contains(saved.To))
                    moves.Add(saved);
            }

            return moves.Count == 0 ? "" : SavedMoves.Write(moves);
        }

        /// <summary>Notes the presses under way as the world saved, from <paramref name="text" />, to take up once the world has loaded.</summary>
        public void Restore(string text) => SavedMoves.Read(text, _resumed);

        // Takes up the presses under way as the world saved, once their pairs are locked again; one whose connectors are not linked
        // yet is tried again on later calls, until the resume window ends.
        void Resume(bool isLast)
        {
            for (var i = _resumed.Count - 1; i >= 0; i--)
            {
                var saved = _resumed[i];
                // Guarded as a step is: a connector that throws drops its press, not the rest.
                try
                {
                    // Unlocked since the world loaded, its press belongs to a docking that is over, whatever locks after.
                    if (_unlockedSinceLoad.Contains(saved.From) || _unlockedSinceLoad.Contains(saved.To))
                    {
                        _resumed.RemoveAt(i);
                        Dropped(saved, "a connector unlocked since the world loaded");
                        continue;
                    }

                    var from = ConnectorOf(saved.From);
                    var to = ConnectorOf(saved.To);
                    var isLinked = from != null && to != null && Docked(from) == to && to.Block.OtherConnector == from.Block;
                    if (!isLinked && !isLast)
                        continue;
                    _resumed.RemoveAt(i);
                    if (!isLinked)
                        Dropped(saved, from == null || to == null ? "a connector is gone" : "its connectors are no longer locked to each other");
                    else
                        Press(from, to);
                }
                catch (Exception failure)
                {
                    // By value: it may have been taken off already, before the throw.
                    _resumed.Remove(saved);
                    MyLog.Default.WriteLineAndConsole("SprocketConnector: a saved press could not be taken up: " + failure);
                }
            }

            if (_resumed.Count == 0)
                _unlockedSinceLoad.Clear();
        }

        // A press made or taken up between two connectors is the saved one between them, if any: it is not taken up again.
        void Resumed(long from, long to)
        {
            if (_resumed.Count == 0)
                return;
            _resumed.RemoveAll(saved => saved.From == from && saved.To == to);
            if (_resumed.Count == 0)
                _unlockedSinceLoad.Clear();
        }

        static void Dropped(SavedMove saved, string why) =>
            MyLog.Default.WriteLineAndConsole($"SprocketConnector: the press from connector {saved.From} to {saved.To}, under way as the world saved, is not taken up: {why}");

        // The connector with this entity id, its setup read; null if there is none.
        static ConnectorBlock ConnectorOf(long id)
        {
            VRage.ModAPI.IMyEntity entity;
            if (!MyAPIGateway.Entities.TryGetEntityById(id, out entity))
                return null;
            var connector = ConnectorBlock.Of(entity as Sandbox.ModAPI.IMyTerminalBlock);
            return connector != null && !connector.Block.MarkedForClose && connector.ReadStorage() ? connector : null;
        }

        // Guarded as a step is: a connector that throws is taken as not docked, and its lock note runs out.
        static ConnectorBlock Docked(ConnectorBlock connector)
        {
            try
            {
                return MoveActions.Docked(connector);
            }
            catch (Exception failure)
            {
                MyLog.Default.WriteLineAndConsole("SprocketConnector: a connector could not be read: " + failure);
                return null;
            }
        }

        ItemKind KindOf(MyDefinitionId what)
        {
            ItemKind kind;
            if (!_kinds.TryGetValue(what, out kind))
                _kinds[what] = kind = ItemKinds.Of(what);
            return kind;
        }

        // A faction's standing changes who may take from whom, with no grid event.
        void FactionsChanged(MyFactionStateChange change, long fromFaction, long toFaction, long playerId, long senderId)
        {
            foreach (var pair in _pairs.Values)
                pair.Cache.Forget();
            foreach (var job in _keepClear.Values)
                job.Forget();
        }

        static TimeSpan Now => MyAPIGateway.Session.ElapsedPlayTime;

        struct Pair : IEquatable<Pair>
        {
            readonly long _first;
            readonly long _second;

            public Pair(long first, long second)
            {
                _first = first;
                _second = second;
            }

            // The pair either way round, for what belongs to both directions.
            public static Pair Either(long a, long b) => a < b ? new Pair(a, b) : new Pair(b, a);

            public bool Equals(Pair other) => _first == other._first && _second == other._second;
            public override bool Equals(object other) => other is Pair && Equals((Pair)other);
            public override int GetHashCode() => _first.GetHashCode() * 397 ^ _second.GetHashCode();
        }
    }
}
