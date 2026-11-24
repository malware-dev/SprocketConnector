using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using SprocketConnector.Setup;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace SprocketConnector.Moving
{
    /// <summary>The moves under way on the server, and what starts them: presses, connectors locking, and items landing in a connector kept clear.</summary>
    /// <remarks>
    ///     A few searches of the conveyor network a tick are shared by every job, a step each in turn. A move is keyed by its
    ///     two connectors, that way round, so a press for a move already waiting or under way is that move.
    /// </remarks>
    public class MoveJobs
    {
        /// <summary>How many searches of the conveyor network the jobs may cost a tick, all together.</summary>
        public const int SearchesPerTick = 10;

        // How many ticks a lock is given for the game to set up both connectors' links to each other.
        const int LockTicks = 60;

        // How many ticks after the world starts lock events are taken as links the game makes again, not new docking.
        const int LoadTicks = 300;

        // How many ticks after the load window the moves saved with the world wait for their connectors to be linked again.
        const int ResumeTicks = 1800;

        readonly Dictionary<Pair, MoveJob> _moves = new Dictionary<Pair, MoveJob>();
        readonly Dictionary<Pair, PairCache> _caches = new Dictionary<Pair, PairCache>();
        readonly HashSet<Pair> _exchanged = new HashSet<Pair>();    // pairs that exchanged on this lock, until they unlock
        readonly HashSet<ConnectorBlock> _restored = new HashSet<ConnectorBlock>();    // locks noted as the world loads
        readonly Dictionary<long, KeepClearJob> _keepClear = new Dictionary<long, KeepClearJob>();
        readonly Dictionary<ConnectorBlock, int> _locking = new Dictionary<ConnectorBlock, int>();
        readonly Dictionary<MyDefinitionId, ItemKind> _kinds = new Dictionary<MyDefinitionId, ItemKind>();
        readonly List<IJob> _jobs = new List<IJob>();
        readonly List<Pair> _ended = new List<Pair>();
        readonly List<ConnectorBlock> _locked = new List<ConnectorBlock>();
        readonly List<SavedMove> _resumed = new List<SavedMove>();    // moves under way as the world saved, taken up once it has loaded
        readonly Func<MyDefinitionId, ItemKind> _kindOf;
        string _unreadable;    // saved moves this version could not read, kept for the version that wrote them
        bool _wroteOwn;    // whether the last writing of the moves held this version's
        readonly HashSet<long> _unlockedSinceLoad = new HashSet<long>();    // while saved moves wait to be taken up
        int _turn;
        int _ticks;
        bool _watchesFactions;

        /// <summary>Initializes the jobs; on the server only.</summary>
        public MoveJobs()
        {
            _kindOf = KindOf;
            _counted = (connector, isUsedUp) =>
            {
                Counted?.Invoke(connector);
                // A total used up has gone from its list: every job on the connector plans again, as on any setup change.
                if (isUsedUp)
                    SetupChanged(connector);
            };
        }

        /// <summary>Raised as a transfer counts down a connector's totals, so every player is told.</summary>
        public event Action<ConnectorBlock> Counted;

        readonly Action<ConnectorBlock, bool> _counted;

        /// <summary>Stops every job and lets go of what they watch.</summary>
        public void Close()
        {
            if (_watchesFactions)
                MyAPIGateway.Session.Factions.FactionStateChanged -= FactionsChanged;
            foreach (var cache in _caches.Values)
                cache.Close();
            foreach (var job in _keepClear.Values)
                job.Close();
            _caches.Clear();
            _keepClear.Clear();
            _moves.Clear();
            _jobs.Clear();
        }

        /// <summary>Starts moving what <paramref name="from" />'s offers and <paramref name="to" />'s requests allow, from the construct of the one to the other's.</summary>
        /// <remarks>
        ///     A move already waiting or under way between the two, that way round, is that move. Nothing starts where the lists
        ///     cannot meet, as with no setup, or where either connector trades, whose conveyors the game never joins.
        /// </remarks>
        /// <returns>Whether a move is under way between the two now.</returns>
        public bool Start(ConnectorBlock from, ConnectorBlock to, bool isAutomatic = false)
        {
            if (from.Setup.Offers.IsEmpty || to.Setup.Requests.IsEmpty || PairCache.IsTrading(from.Block) || PairCache.IsTrading(to.Block))
                return false;
            // Locked within one construct, as a piston head docking to its own base: there is no other side to move to.
            if (MyAPIGateway.GridGroups.HasConnection(from.Block.CubeGrid, to.Block.CubeGrid, GridLinkTypeEnum.Mechanical))
                return false;
            var key = new Pair(from.Block.EntityId, to.Block.EntityId);
            MoveJob old;
            if (_moves.TryGetValue(key, out old))
            {
                if (!old.IsDone && old.IsStillDocked())
                {
                    // A press joins the move under way, which is then the player's: Automatic going off no longer ends it.
                    if (!isAutomatic)
                        old.Press();
                    Resumed(key);
                    return true;
                }
            }

            // Made first, so a failure leaves any earlier one as it was; one left from an earlier lock, not yet visited, is replaced.
            var job = new MoveJob(from, to, isAutomatic, CacheOf(from, to), _kindOf, _counted, Now);
            if (old != null)
                _jobs.Remove(old);
            _moves[key] = job;
            _jobs.Add(job);
            Resumed(key);
            return true;
        }

        // A move started or joined between two connectors is the saved one between them, if any: it is not taken up again.
        void Resumed(Pair key)
        {
            for (var i = _resumed.Count - 1; i >= 0; i--)
            {
                if (new Pair(_resumed[i].From, _resumed[i].To).Equals(key))
                    _resumed.RemoveAt(i);
            }

            if (_resumed.Count == 0)
                _unlockedSinceLoad.Clear();
        }

        /// <summary>Notes that <paramref name="connector" /> has locked or unlocked; on lock, the pair exchanges by itself if both are automatic.</summary>
        /// <remarks>
        ///     The game raises this before it links the two connectors to each other, so the exchange is started over the next
        ///     ticks, once both see each other.
        /// </remarks>
        public void LockChanged(ConnectorBlock connector)
        {
            // The game sets the lock flag before raising this (its sources, 2026-11-21): unlocked now is an unlock, undone at once,
            // so a lock that follows soon after starts afresh. A lock is matched over the next ticks, as the game links the two
            // connectors to each other only after.
            if (connector.Block.Status != Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected)
                Undocked(connector);
            _locking[connector] = LockTicks;
            // Locked, Throw out no longer empties it: a lock ends any rest of the connector's Keep clear job, keeping its refusals,
            // as the conveyors did not change. Not for links the game makes again as the world loads, nor an empty connector.
            if (_ticks >= LoadTicks && connector.Block.Status == Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected && connector.Setup.KeepsClear
                && (connector.Block.GetInventory(0)?.ItemCount ?? 0) > 0)
                KeepClear(connector, endsRest: true);
            // Links the game makes again as a world loads are no new docking, and start no exchange.
            if (_ticks < LoadTicks && connector.Block.Status == Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected)
                _restored.Add(connector);
        }

        // Its moves end, and what its pairs learned is about grids no longer joined.
        void Undocked(ConnectorBlock connector)
        {
            foreach (var job in _moves.Values)
            {
                if (job.From.Connector == connector || job.To.Connector == connector)
                    job.End();
            }

            var id = connector.Block.EntityId;
            // Only after the load window: as the world loads, the game may report a connector unlocked before linking it again.
            if (_resumed.Count > 0 && _ticks >= LoadTicks)
                _unlockedSinceLoad.Add(id);
            _ended.Clear();
            foreach (var pair in _caches)
            {
                if (pair.Key.Has(id))
                    _ended.Add(pair.Key);
            }

            foreach (var pair in _ended)
            {
                _caches[pair].Close();
                _caches.Remove(pair);
            }

            _ended.Clear();
            _exchanged.RemoveWhere(pair => pair.Has(id));
        }

        /// <summary>Has every move of <paramref name="connector" /> plan again from its setup as it now is, and clears it if it is now set to keep clear.</summary>
        /// <remarks>An automatic move whose connectors are no longer both automatic ends.</remarks>
        public void SetupChanged(ConnectorBlock connector)
        {
            foreach (var job in _moves.Values)
            {
                if (job.From.Connector != connector && job.To.Connector != connector)
                    continue;
                if (job.IsAutomatic && !(job.From.Connector.Setup.IsAutomatic && job.To.Connector.Setup.IsAutomatic))
                    job.End();
                else
                    job.Replan();
            }

            KeepClearJob keepClear;
            if (connector.Setup.KeepsClear)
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
                if (job.IsDone)
                    _jobs.Add(job);
                job.Wake(isChanged);
                if (endsRest)
                    job.EndRest(false);
                return;
            }

            job = new KeepClearJob(connector, _kindOf);
            // As the world loads its conveyors are not joined yet, and every move would be refused for a minute: it waits first.
            if (_ticks < LoadTicks)
                job.WaitUntil(Now + TimeSpan.FromSeconds(5));
            _keepClear[id] = job;
            _jobs.Add(job);
        }

        /// <summary>Forgets <paramref name="connector" />, closing: its jobs end, and what they watch is let go.</summary>
        public void Closed(ConnectorBlock connector)
        {
            KeepClearJob job;
            if (_keepClear.TryGetValue(connector.Block.EntityId, out job))
            {
                job.Close();
                _keepClear.Remove(connector.Block.EntityId);
                _jobs.Remove(job);
            }

            // As on undocking: the game may raise no unlock for a connector that goes with its grid.
            _locking.Remove(connector);
            _restored.Remove(connector);
            Undocked(connector);
        }

        /// <summary>Runs the jobs for a tick.</summary>
        public void Update()
        {
            // Watched from the first tick: the factions may not be ready as the session loads.
            if (!_watchesFactions)
            {
                _watchesFactions = true;
                MyAPIGateway.Session.Factions.FactionStateChanged += FactionsChanged;
            }

            if (_ticks < LoadTicks + ResumeTicks)
            {
                _ticks++;
                // Once a second through the resume window, as the game links docked pairs again over the first ticks.
                if (_ticks >= LoadTicks && _resumed.Count > 0 && (_ticks - LoadTicks) % 60 == 0)
                    Resume(_ticks + 60 > LoadTicks + ResumeTicks);
            }
            StartExchanges();
            if (_jobs.Count == 0)
                return;
            var now = Now;
            ForgetCounts();
            // Once a tick, not on every turn: it reads the trading setting, a terminal property.
            foreach (var move in _moves.Values)
            {
                if (!move.IsDone && !IsStillDocked(move))
                    move.End();
            }

            // A step each in turn, from where the last tick stopped, until the searches are spent or no job spends any.
            var searches = SearchesPerTick;
            var idle = 0;
            while (searches > 0 && _jobs.Count > 0 && idle < _jobs.Count)
            {
                if (_turn >= _jobs.Count)
                    _turn = 0;
                var job = _jobs[_turn];
                if (!job.IsDone && Step(job, now))
                {
                    searches--;
                    idle = 0;
                    // What one job moved changes what the others count: a station serving two ships is counted afresh.
                    ForgetCounts();
                }
                else
                    idle++;

                if (job.IsDone)
                {
                    // Its idle turn no longer counts, as it is gone from the round.
                    if (idle > 0)
                        idle--;
                    Remove(job);
                    continue;
                }

                _turn++;
            }
        }

        /// <summary>The moves under way, as text to save with the world; empty if there are none.</summary>
        /// <remarks>
        ///     The saved moves not taken up yet are kept in it, so a save as the world loads loses none. Saved text this version
        ///     could not read, as from a newer one, is kept as it was while no move of this version's is under way.
        /// </remarks>
        public string Saved()
        {
            var moves = new List<SavedMove>();
            foreach (var move in _moves.Values)
            {
                if (!move.IsDone)
                    moves.Add(new SavedMove(move.From.Connector.Block.EntityId, move.To.Connector.Block.EntityId, move.IsAutomatic));
            }

            // One taken up already is among the moves under way, and is not saved twice.
            // Nor one whose docking is over, unlocked since the world loaded.
            foreach (var saved in _resumed)
            {
                MoveJob live;
                if ((!_moves.TryGetValue(new Pair(saved.From, saved.To), out live) || live.IsDone)
                    && !_unlockedSinceLoad.Contains(saved.From) && !_unlockedSinceLoad.Contains(saved.To))
                    moves.Add(saved);
            }

            _wroteOwn = moves.Count > 0;
            return moves.Count == 0 ? _unreadable ?? "" : SavedMoves.Write(moves);
        }

        /// <summary>Notes that the world has saved: saved over by this version's moves, text it could not read is gone, and never comes back.</summary>
        /// <remarks>Only on a save: the moves are also written as a player joins, which saves nothing.</remarks>
        public void WorldSaved()
        {
            // The save's own writing, which the game asks for just before.
            if (_wroteOwn)
                _unreadable = null;
        }

        /// <summary>Whether there are moves under way, saved ones still to take up, or saved text this version could not read: what the world's save must keep.</summary>
        public bool HasMoves => _moves.Count > 0 || _resumed.Count > 0 || _unreadable != null;

        /// <summary>Notes the moves under way as the world saved, from <paramref name="text" />, to take up once the world has loaded.</summary>
        public void Restore(string text)
        {
            var trouble = SavedMoves.Read(text, _resumed);
            if (trouble.Length == 0)
                return;
            _unreadable = text;
            MyLog.Default.WriteLineAndConsole("SprocketConnector: " + trouble + "; the moves under way as the world saved are not taken up");
        }

        // Takes up the moves under way as the world saved, once its locks are made again: each whose connectors are locked to
        // each other plans afresh from what the constructs hold now, and waits for their conveyors to join as on docking. One
        // whose connectors are not linked yet is tried again on later calls, until the resume window ends.
        void Resume(bool isLast)
        {
            for (var i = _resumed.Count - 1; i >= 0; i--)
            {
                var saved = _resumed[i];
                // Guarded as a step is: a connector that throws drops its move, not the rest.
                try
                {
                    // Unlocked since the world loaded, its saved move belongs to a docking that is over, whatever locks after.
                    if (_unlockedSinceLoad.Contains(saved.From) || _unlockedSinceLoad.Contains(saved.To))
                    {
                        _resumed.RemoveAt(i);
                        Dropped(saved, "a connector unlocked since the world loaded");
                        continue;
                    }

                    // Not found yet, or not linked to each other yet, as the game may do either late on a large world: tried again.
                    var from = ConnectorOf(saved.From);
                    var to = ConnectorOf(saved.To);
                    var isLinked = from != null && to != null && Docked(from) == to && to.Block.OtherConnector == from.Block;
                    if (!isLinked && !isLast)
                        continue;
                    _resumed.RemoveAt(i);
                    if (!isLinked)
                        Dropped(saved, from == null || to == null ? "a connector is gone" : "its connectors are no longer locked to each other");
                    else if (from.Setup.IsUnreadable || to.Setup.IsUnreadable)
                        Dropped(saved, "a setup was saved by a newer version");
                    // An automatic move goes on only while both connectors are still automatic, as one under way would.
                    else if (saved.IsAutomatic && !(from.Setup.IsAutomatic && to.Setup.IsAutomatic))
                        Dropped(saved, "a connector is no longer automatic");
                    else if (!Start(from, to, saved.IsAutomatic))
                        Dropped(saved, "its lists no longer meet, a connector trades, or the two are one construct now");
                }
                catch (Exception failure)
                {
                    // By value: it may have been taken off already, before the throw.
                    _resumed.Remove(saved);
                    MyLog.Default.WriteLineAndConsole("SprocketConnector: a saved move could not be taken up: " + failure);
                }
            }

            if (_resumed.Count == 0)
                _unlockedSinceLoad.Clear();
        }

        static void Dropped(SavedMove saved, string why) =>
            MyLog.Default.WriteLineAndConsole($"SprocketConnector: the move from connector {saved.From} to {saved.To}, under way as the world saved, is not taken up: {why}");

        // The connector with this entity id, its setup read; null if there is none.
        static ConnectorBlock ConnectorOf(long id)
        {
            VRage.ModAPI.IMyEntity entity;
            if (!MyAPIGateway.Entities.TryGetEntityById(id, out entity))
                return null;
            var connector = ConnectorBlock.Of(entity as Sandbox.ModAPI.IMyTerminalBlock);
            return connector != null && !connector.Block.MarkedForClose && connector.ReadStorage() ? connector : null;
        }

        // A step that throws ends its job, logged, rather than taking the server down with it every tick.
        static bool Step(IJob job, TimeSpan now)
        {
            try
            {
                return job.Step(now);
            }
            catch (Exception failure)
            {
                MyLog.Default.WriteLineAndConsole("SprocketConnector: a move failed and was stopped: " + failure);
                job.Fail();
                return false;
            }
        }

        // Guarded as a step is: a throw ends the move, logged, rather than taking the server down every tick.
        static bool IsStillDocked(MoveJob move)
        {
            try
            {
                return move.IsStillDocked();
            }
            catch (Exception failure)
            {
                MyLog.Default.WriteLineAndConsole("SprocketConnector: a move failed and was stopped: " + failure);
                return false;
            }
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

        void Remove(IJob job)
        {
            _jobs.Remove(job);
            var move = job as MoveJob;
            if (move == null)
                return;
            var key = new Pair(move.From.Connector.Block.EntityId, move.To.Connector.Block.EntityId);
            MoveJob listed;
            if (_moves.TryGetValue(key, out listed) && listed == move)
                _moves.Remove(key);
        }

        void ForgetCounts()
        {
            // Keep clear counts nothing: only the moves.
            foreach (var job in _moves.Values)
                job.ForgetCounts();
        }

        // Locks noted over the last ticks: once both connectors see each other, an exchange both ways if both are automatic.
        void StartExchanges()
        {
            if (_locking.Count == 0)
                return;
            _locked.Clear();
            _locked.AddRange(_locking.Keys);
            foreach (var connector in _locked)
            {
                var other = connector.Block.MarkedForClose ? null : Docked(connector);
                if (other != null && other.Block.OtherConnector == connector.Block)
                {
                    _locking.Remove(connector);
                    _locking.Remove(other);
                    var isRestored = _restored.Remove(connector) | _restored.Remove(other);
                    // The second connector's lock event may come ticks after the first: one exchange a docking.
                    if (_exchanged.Add(Pair.Either(connector.Block.EntityId, other.Block.EntityId)) && !isRestored && connector.Setup.IsAutomatic && other.Setup.IsAutomatic)
                    {
                        // Guarded as a step is: Start reads the trading setting and the grid groups.
                        try
                        {
                            Start(connector, other, true);
                            Start(other, connector, true);
                        }
                        catch (Exception failure)
                        {
                            MyLog.Default.WriteLineAndConsole("SprocketConnector: an exchange could not start: " + failure);
                        }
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
                    _restored.Remove(connector);
                }
                else
                    _locking[connector] = left;
            }

            _locked.Clear();
        }

        PairCache CacheOf(ConnectorBlock a, ConnectorBlock b)
        {
            var key = Pair.Either(a.Block.EntityId, b.Block.EntityId);
            PairCache cache;
            if (!_caches.TryGetValue(key, out cache))
                _caches[key] = cache = new PairCache();
            return cache;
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
            foreach (var cache in _caches.Values)
                cache.Forget();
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

            public bool Has(long id) => _first == id || _second == id;
            public bool Equals(Pair other) => _first == other._first && _second == other._second;
            public override bool Equals(object other) => other is Pair && Equals((Pair)other);
            public override int GetHashCode() => _first.GetHashCode() * 397 ^ _second.GetHashCode();
        }
    }
}
