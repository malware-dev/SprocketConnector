using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using SprocketConnector.Setup;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>One direction of a docked pair on the server, from one construct to the other: its record for as long as the pair stays locked.</summary>
    /// <remarks>
    ///     It plans nothing while either connector has Automatic off and no press is being carried out, while the pair trades
    ///     or is one construct, or while the lists cannot meet. Otherwise it waits until the game reports the two sides
    ///     connected, then normalizes: for each item type, how much goes its way, from both sides' lists and counts less what
    ///     other moves have reserved; a type on a loop through the docked network moves along no part of it, judged from the
    ///     lists, so nothing ever goes back and forth. The plan is a promise, reserved against every other move until moved.
    ///     Before each transfer the live count is taken again, and the least of what is left of the plan and what is there now
    ///     moves, as players and machines take items regardless. Done, an automatic record idles until woken: by the mod
    ///     delivering into the construct it takes from, or taking out of the construct it fills, a press, or a slow sweep.
    /// </remarks>
    public class MoveJob : IJob
    {
        static readonly TimeSpan FirstWaitStep = TimeSpan.FromSeconds(1);
        static readonly TimeSpan LaterWaitStep = TimeSpan.FromSeconds(10);
        static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(10);
        static readonly TimeSpan BlockedRest = TimeSpan.FromSeconds(10);

        // How long a record whose step threw rests: a while after the first, longer after more, so one that throws every time
        // costs a log line a minute.
        static readonly TimeSpan FirstFailureRest = TimeSpan.FromSeconds(10);
        static readonly TimeSpan LaterFailureRest = TimeSpan.FromSeconds(60);

        // How often an idle record looks again by itself, for what arrives other than by the mod's own transfers.
        static readonly TimeSpan SweepPeriod = TimeSpan.FromSeconds(30);

        // How soon a woken record may normalize again: a burst of transfers wakes it once.
        static readonly TimeSpan WakeGap = TimeSpan.FromSeconds(1);

        // Below this an ore's or ingot's amount is counting noise, as stock levels summed from six-decimal amounts leave.
        const double NoiseFloor = 0.01;

        // The least of a gas worth moving: the screen gives gas totals in whole litres.
        const double LeastLitres = 1;

        readonly DockedPair _pair;
        readonly PairCache _cache;
        readonly INetwork _network;
        Construct _fromConstruct;
        Construct _toConstruct;
        readonly Func<MyDefinitionId, ItemKind> _kindOf;
        readonly Action<ConnectorBlock, bool> _counted;
        readonly Action<MoveJob> _moved;
        readonly Action<IJob> _due;
        readonly Dictionary<MyDefinitionId, double> _remaining = new Dictionary<MyDefinitionId, double>();
        readonly List<MyDefinitionId> _plan = new List<MyDefinitionId>();
        readonly TimeSpan _sweepOffset;
        readonly TimeSpan _notBefore;
        TimeSpan _started = TimeSpan.MinValue;
        TimeSpan _nextCheck;
        bool _isConnected;
        bool _isOff;
        bool _needsPlan = true;
        bool _plansAtOnce = true;
        TimeSpan _lastPlan;
        int _next;
        int _plannedUnder;
        int _blocked;
        bool _hasRested;
        TimeSpan _sleepsUntil;
        TimeSpan _idleUntil;
        TimeSpan _failedUntil;
        int _failures;
        bool _wokenWhileBusy;

        /// <summary>Initializes the record of the direction from <paramref name="from" />'s construct to <paramref name="to" />'s, two connectors of <paramref name="pair" />.</summary>
        /// <remarks>
        ///     <paramref name="counted" /> is told each connector whose totals a transfer counted down, and whether one was used
        ///     up; <paramref name="moved" /> each transfer that moved something; <paramref name="due" /> each time the record
        ///     has work sooner than it last said. <paramref name="sweepOffset" /> spreads the records' sweeps over the ticks, and
        ///     nothing is done before <paramref name="notBefore" />.
        /// </remarks>
        public MoveJob(DockedPair pair, ConnectorBlock from, ConnectorBlock to, INetwork network, Func<MyDefinitionId, ItemKind> kindOf,
            Action<ConnectorBlock, bool> counted, Action<MoveJob> moved, Action<IJob> due, TimeSpan sweepOffset, TimeSpan notBefore)
        {
            _pair = pair;
            _cache = pair.Cache;
            From = new ConstructSide(from, network.Walks, network.Counts, true);
            To = new ConstructSide(to, network.Walks, network.Counts, true);
            _network = network;
            _kindOf = kindOf;
            _counted = counted;
            _moved = moved;
            _due = due;
            _sweepOffset = sweepOffset;
            _notBefore = notBefore;
            _nextCheck = notBefore;
        }

        /// <summary>The side items leave.</summary>
        public ConstructSide From { get; }

        /// <summary>The side items reach.</summary>
        public ConstructSide To { get; }

        /// <summary>The other direction of the same pair.</summary>
        public MoveJob Partner => _pair.AToB == this ? _pair.BToA : _pair.AToB;

        /// <summary>Returns true while both connectors have Automatic on, so the record moves by itself.</summary>
        public bool IsAutomatic => From.Connector.IsAutomatic && To.Connector.IsAutomatic;

        /// <summary>Returns true once the pair has unlocked and the record is gone.</summary>
        public bool IsDone { get; private set; }

        /// <summary>Whether a press is being carried out: the record rests and tries again while docked until it has moved what it could.</summary>
        public bool IsPressed { get; private set; }

        /// <summary>Raised as a press stops being carried out, with how it ended.</summary>
        public event Action<MoveJob, PressEnd> PressEnded;

        /// <summary>Raised as a press starts resting, true, with nothing it can move now, or moves again, false.</summary>
        public event Action<MoveJob, bool> PressRested;

        /// <summary>Raised as the record has moved what its plan held, having moved something.</summary>
        public event Action<MoveJob> Exchanged;

        /// <summary>Returns true while the record has something planned to move and is not resting.</summary>
        public bool IsExchanging => !IsDone && !_isOff && _plan.Count > 0 && _sleepsUntil == TimeSpan.Zero && _failedUntil == TimeSpan.Zero;

        /// <summary>Raised as <see cref="IsExchanging" /> changes, as last looked at.</summary>
        public event Action<MoveJob> ExchangingChanged;

        /// <summary>The locked pair this record is a direction of.</summary>
        public DockedPair Pair => _pair;

        /// <summary>Raises <see cref="ExchangingChanged" /> where <see cref="IsExchanging" /> changed since last looked at.</summary>
        /// <remarks>Looked at after each step and wherever the record changes outside one: a few field reads.</remarks>
        public void LookExchanging()
        {
            var isExchanging = IsExchanging;
            if (isExchanging == _wasExchanging)
                return;
            _wasExchanging = isExchanging;
            ExchangingChanged?.Invoke(this);
        }

        bool _wasExchanging;
        bool _isResting;
        bool _hasMoved;

        // The press ends: nothing more is the player's, and those waiting on it are told how.
        void EndPress(PressEnd end)
        {
            if (!IsPressed)
                return;
            IsPressed = false;
            Rested(false, false);
            PressEnded?.Invoke(this, end);
        }

        // A press starts or stops resting; told only where it changed, and where tells.
        void Rested(bool isResting, bool tells = true)
        {
            if (_isResting == isResting)
                return;
            _isResting = isResting;
            if (tells && IsPressed)
                PressRested?.Invoke(this, isResting);
        }

        /// <summary>Stops carrying out the press: an automatic record moves on as it would have without one, any other plans nothing more.</summary>
        public void Unpress()
        {
            if (IsDone || !IsPressed)
                return;
            EndPress(PressEnd.Stopped);
            if (!IsAutomatic)
                GoOff();
            LookExchanging();
        }

        /// <inheritdoc />
        public TimeSpan DueAt
        {
            get
            {
                if (IsDone || _isOff)
                    return TimeSpan.MaxValue;
                var due = Due();
                return due < _notBefore ? _notBefore : due;
            }
        }

        // When the record next has work, as Step goes through its states in the same order.
        TimeSpan Due()
        {
            if (_failedUntil != TimeSpan.Zero)
                return _failedUntil;
            if (!_isConnected)
                return _nextCheck;
            if (_needsPlan)
                return _plansAtOnce ? TimeSpan.Zero : _lastPlan + WakeGap;
            if (_idleUntil != TimeSpan.Zero)
                return _idleUntil;
            if (_sleepsUntil != TimeSpan.Zero)
                return _sleepsUntil;
            return TimeSpan.Zero;
        }

        /// <summary>Returns how much of <paramref name="what" /> the record has promised and not moved yet.</summary>
        public double Remaining(MyDefinitionId what)
        {
            double left;
            return _remaining.TryGetValue(what, out left) ? left : 0;
        }

        /// <summary>The construct items leave, as last attached; null before the record first normalizes.</summary>
        public Construct FromConstruct => _fromConstruct;

        /// <summary>The construct items reach, as last attached; null before the record first normalizes.</summary>
        public Construct ToConstruct => _toConstruct;

        // Sets what the record promises of what, reserving the change against both constructs.
        void PromiseOf(MyDefinitionId what, double amount)
        {
            var change = amount - Remaining(what);
            if (amount > 0)
                _remaining[what] = amount;
            else
                _remaining.Remove(what);
            _fromConstruct?.ReserveOut(what, change);
            _toConstruct?.ReserveIn(what, change);
        }

        void Unpromise(MyDefinitionId what) => PromiseOf(what, 0);

        void UnpromiseAll()
        {
            _promised.Clear();
            _promised.AddRange(_remaining.Keys);
            foreach (var what in _promised)
                Unpromise(what);
        }

        readonly List<MyDefinitionId> _promised = new List<MyDefinitionId>();

        // Attaches the record to the records of its two constructs as the game groups them now: a construct split or joined
        // meanwhile is another record, and what the record promised is let go from the old ones first.
        void Attach(bool isFresh)
        {
            var from = _network.ConstructOf(From.Connector);
            var to = _network.ConstructOf(To.Connector);
            if (from != _fromConstruct || to != _toConstruct)
            {
                // A construct regrouped meanwhile changes the network the loops were worked out over.
                if (_fromConstruct != null)
                    _network.Regrouped();
                Detach();
                _fromConstruct = from;
                _toConstruct = to;
                from.Giving.Add(this);
                to.Taking.Add(this);
            }

            from.ListedBy(From, isFresh);
            to.ListedBy(To, isFresh);
        }

        /// <summary>Lets go of everything the record promised, and of its constructs' records.</summary>
        public void Detach()
        {
            UnpromiseAll();
            _fromConstruct?.Giving.Remove(this);
            _toConstruct?.Taking.Remove(this);
            _fromConstruct?.Unlisted(From);
            _toConstruct?.Unlisted(To);
            _fromConstruct = null;
            _toConstruct = null;
        }

        /// <summary>Has the record normalize again at once, from what is held now, as a press asks: until it has nothing left to move, it is the player's.</summary>
        /// <remarks>While pressed, it moves with Automatic off, and finding no room it rests and tries again while docked, rather than going idle.</remarks>
        public void Press()
        {
            IsPressed = true;
            Replan();
        }

        /// <summary>Has the record normalize again soon, as something it may move has arrived or left; at most once a second.</summary>
        /// <remarks>A record busy moving is not stopped for it: it normalizes again once its plan is done.</remarks>
        public void Wake()
        {
            if (IsDone || _isOff)
                return;
            // Busy moving, or resting from a block, it is noted: the rest runs its course, which a wake a transfer would cut
            // short, and a busy plan is finished first.
            if (!_needsPlan && _idleUntil == TimeSpan.Zero && (_plan.Count > 0 || _sleepsUntil != TimeSpan.Zero))
            {
                _wokenWhileBusy = true;
                return;
            }

            // A transfer says only that more may be had: the listing stands, and a blocked record keeps its one rest, so a full ship
            // goes idle rather than trying every ten seconds while another unloads.
            if (!_needsPlan)
                _listsAsBefore = true;
            _needsPlan = true;
            _due(this);
        }

        // Normalizing for a transfer alone, with the listings as they were: they are made again by a sweep, a press, a setup
        // change or the grids changing.
        bool _listsAsBefore;
        bool _hasListed;
        TimeSpan _listedAt;
        int _fromGeneration;
        int _toGeneration;

        /// <summary>Has the plan made again at once, from the setups and the pair as they now are.</summary>
        public void Replan()
        {
            if (IsDone)
                return;
            _isOff = false;
            _needsPlan = true;
            _plansAtOnce = true;
            _listsAsBefore = false;
            // A plan from changed lists gets its own rest, as the first one's refusals may still stand.
            _hasRested = false;
            _due(this);
        }

        /// <summary>Lets go of the record for good, with what it promised, as its pair unlocked.</summary>
        public void Drop()
        {
            if (IsDone)
                return;
            IsDone = true;
            _plan.Clear();
            Detach();
            EndPress(PressEnd.Undocked);
            LookExchanging();
        }

        /// <inheritdoc />
        public void Fail(TimeSpan now)
        {
            if (IsDone)
                return;
            _failures++;
            _failedUntil = now + (_failures <= 1 ? FirstFailureRest : LaterFailureRest);
            Rested(true);
            _plan.Clear();
            _needsPlan = true;
            _plansAtOnce = true;
            _listsAsBefore = false;
            // Guarded: Fail is reached from the handler of a step that threw, where a throw would leave the game's update.
            try
            {
                UnpromiseAll();
            }
            catch (Exception failure)
            {
                VRage.Utils.MyLog.Default.WriteLineAndConsole("SprocketConnector: a move could not let go of what it promised: " + failure);
            }
        }

        // Whether the record is to plan at all: a pair items may cross, Automatic on both connectors or a press being carried out,
        // and lists that can meet.
        bool IsToRun => _pair.IsUsable && (IsPressed || IsAutomatic) && !From.Connector.Setup.Offers.IsEmpty && !To.Connector.Setup.Requests.IsEmpty;

        // Still docked as it was: whole, locked to each other, and two constructs. Trading is left to the pair's own look: the
        // game refuses its conveyors meanwhile, and reading it is a terminal property.
        bool IsLinked()
        {
            var from = From.Connector.Block;
            var to = To.Connector.Block;
            return !from.MarkedForClose && !to.MarkedForClose
                && from.Status == Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected && from.OtherConnector == to
                && !MyAPIGateway.GridGroups.HasConnection(from.CubeGrid, to.CubeGrid, GridLinkTypeEnum.Mechanical);
        }

        /// <summary>Takes one step, which may cost one search of the conveyor network or a count of both constructs; returns true if it did.</summary>
        public bool Step(TimeSpan now)
        {
            if (IsDone || _isOff || now < _notBefore)
                return false;
            if (_failedUntil != TimeSpan.Zero)
            {
                if (now < _failedUntil)
                    return false;
                _failedUntil = TimeSpan.Zero;
            }

            if (_needsPlan)
            {
                // Woken by transfers, at most once a second; a press or a setup change at once.
                if (!_plansAtOnce && now - _lastPlan < WakeGap)
                    return false;
                if (!IsToRun)
                {
                    EndPress(_pair.IsTrading ? PressEnd.Trading : !_pair.IsUsable ? PressEnd.Undocked : PressEnd.NothingListed);
                    GoOff();
                    return false;
                }

                if (!_isConnected)
                    return Wait(now);
                return Normalize(now);
            }

            if (!_isConnected)
                return Wait(now);
            // Idle: nothing to do until woken, or the sweep comes round. Grid changes do not wake it, as welding raises them every
            // second; the sweep takes them in.
            if (_idleUntil != TimeSpan.Zero)
            {
                if (now < _idleUntil)
                    return false;
                _needsPlan = true;
                _plansAtOnce = true;
                return Step(now);
            }

            // A rest holds against grid changes too; waking from it, what was refused is tried again, or a refusal kept a
            // minute would outlast the rest.
            if (_sleepsUntil != TimeSpan.Zero)
            {
                if (now < _sleepsUntil)
                    return false;
                _cache.ForgetRefusals(From.TakeFrom);
                _needsPlan = true;
                _plansAtOnce = true;
                return Step(now);
            }

            // Grids changed under the plan: their inventories are listed again.
            if (_cache.ChangesAt(now) != _plannedUnder)
                return Normalize(now);
            if (_plan.Count == 0)
            {
                Finish(now);
                return false;
            }

            if (_next >= _plan.Count)
                _next = 0;
            var what = _plan[_next];
            // Set aside as having nowhere to go: counted blocked again, not dropped, so a plan whose every type is set aside rests and
            // tries them all again.
            if (_stuck.Contains(what))
                return Blocked(now);
            // As the game holds it: an amount its fixed-point numbers round to nothing cannot move at all.
            var amount = (double)(MyFixedPoint)Math.Min(Remaining(what), Amount(what));
            if (amount < Floor(what) || amount <= 0)
            {
                // Nothing more of it to move, now: the rest of the promise is let go, not chased.
                _plan.RemoveAt(_next);
                Unpromise(what);
                _blocked = 0;
                return false;
            }

            // A loop closed since the plan was made, by a docking or a setup elsewhere: the type moves no further along it.
            if (_network.IsLooped(this, what))
            {
                _plan.RemoveAt(_next);
                Unpromise(what);
                _blocked = 0;
                return false;
            }

            // Still locked, and still two constructs: a merge between the pair's looks would otherwise move items within one
            // construct and count totals down for it. Trading needs no check here: the game refuses its conveyors.
            if (!IsLinked())
            {
                Unlinked();
                return false;
            }

            if (_kindOf(what) == ItemKind.Gas)
            {
                var step = MoveGas(what, amount);
                if (step == GasStep.Moved)
                    return Stepped();
                // Every tank's pace used up this tick, nothing blocked: the other types go first, and as the tanks' allowance
                // builds up with each tick missed, up to a second's worth (TankFlows), the gas keeps the game's pace.
                if (step == GasStep.Paced)
                {
                    _next++;
                    return false;
                }
            }
            else if (MoveSome(what, amount, now))
                return Stepped();

            // A type with nowhere to go now, full or refused, lets go of its promise at once, so one full ship never keeps the
            // others from it, and is set aside until the record next normalizes.
            Unpromise(what);
            _stuck.Add(what);
            // What it let go may be another ship's now: the construct's other records look again. Only the first time: a record
            // that has rested already is blocked as before, and waking the others again would have two full ships wake each other.
            if (!_hasRested)
                _network.Freed(this);
            return Blocked(now);
        }

        // Something moved: on to the next type.
        bool Stepped()
        {
            _blocked = 0;
            _hasMoved = true;
            Rested(false);
            _next++;
            return true;
        }

        // Found no longer docked as it was: the record goes off, its refusals, learned as the conveyors parted, forgotten, and the
        // pair looks at itself at once, dropping the records if it unlocked.
        void Unlinked()
        {
            _cache.ForgetRefusals();
            EndPress(PressEnd.Undocked);
            GoOff();
            _network.Unlinked(_pair);
        }

        // A type with nowhere to go: the other types first. Once none can go, the record rests and tries again; an automatic one
        // not pressed, that has rested once, goes idle instead, until woken or swept. Resting, it lets go of what it promised, so
        // other records are not kept from it while it waits; it promises afresh, and tries every type again, on waking.
        bool Blocked(TimeSpan now)
        {
            _next++;
            if (++_blocked >= _plan.Count)
            {
                _blocked = 0;
                if (IsAutomatic && !IsPressed && _hasRested)
                    Settle(now);
                else
                {
                    _hasRested = true;
                    _sleepsUntil = now + BlockedRest;
                    UnpromiseAll();
                    Rested(true);
                }
            }

            return false;
        }

        readonly HashSet<MyDefinitionId> _stuck = new HashSet<MyDefinitionId>();

        // Nothing left to move: a press is carried out.
        void Finish(TimeSpan now)
        {
            _failures = 0;
            var hasMoved = _hasMoved;
            _hasMoved = false;
            EndPress(PressEnd.Done);
            Settle(now);
            if (hasMoved)
                Exchanged?.Invoke(this);
        }

        // Done for now, by finishing or finding no room: woken meanwhile, it normalizes again at once; otherwise an automatic
        // record idles, and any other goes off until a press or a setup change.
        void Settle(TimeSpan now)
        {
            if (_wokenWhileBusy)
            {
                _wokenWhileBusy = false;
                _needsPlan = true;
                _listsAsBefore = true;
                // Its promises are let go meanwhile, as for a rest: it promises afresh as it normalizes.
                UnpromiseAll();
                _plan.Clear();
                return;
            }

            if (IsAutomatic)
                GoIdle(now);
            else
                GoOff();
        }

        // Plans nothing until a press, a setup change or the pair changing replans it; what it promised is let go. A press still
        // being carried out ends as stopped, so nothing waiting on it waits for ever; its callers end it first, with their own end.
        void GoOff()
        {
            _isOff = true;
            EndPress(PressEnd.Stopped);
            _hasMoved = false;
            UnpromiseAll();
            _plan.Clear();
            _sleepsUntil = TimeSpan.Zero;
            _idleUntil = TimeSpan.Zero;
        }

        // Idle until the sweep comes round, at this record's own offset, or until woken; what it promised is let go.
        void GoIdle(TimeSpan now)
        {
            // Its pair keeps watching the grids: a change only sets a flag, and it is how a container built meanwhile is listed as
            // the record next normalizes. Its one rest is its again for the next time it normalizes.
            _hasRested = false;
            _hasMoved = false;
            UnpromiseAll();
            _plan.Clear();
            _sleepsUntil = TimeSpan.Zero;
            // The first of this record's sweep times after now.
            _idleUntil = _sweepOffset;
            if (now >= _sweepOffset)
                _idleUntil += TimeSpan.FromTicks(((now - _sweepOffset).Ticks / SweepPeriod.Ticks + 1) * SweepPeriod.Ticks);
        }

        // Asks the game whether the two connectors are joined yet: once a second at first, then every ten seconds, for as long
        // as they stay locked, so a pair whose conveyors never join costs little.
        bool Wait(TimeSpan now)
        {
            if (now < _nextCheck)
                return false;
            if (_started == TimeSpan.MinValue)
                _started = now;
            _nextCheck = now + (now - _started < FirstWait ? FirstWaitStep : LaterWaitStep);
            var from = From.Connector.Block.GetInventory(0);
            var to = To.Connector.Block.GetInventory(0);
            _isConnected = from != null && to != null && from.IsConnectedTo(to);
            // The same two connectors: joined one way round, they are joined the other, and the partner need not ask again.
            if (_isConnected && Partner != null)
                Partner._isConnected = true;
            return true;
        }

        // Normalizes this record: what it promises of every type, from counts less what other records have reserved. A type on a
        // loop through the docked network moves in no direction of it, judged from the lists alone, never from what is held: a
        // record normalizes again and again while docked, and a judgement from counts would let a type go one way on one sweep
        // and back on the next. A walk over both constructs: it counts against the tick's budget, as one step. A list's kinds and
        // all-except mode name no types themselves, so the types come from what is held.
        bool Normalize(TimeSpan now)
        {
            if (!IsLinked())
            {
                Unlinked();
                return false;
            }

            _network.Counts.Plans++;
            _wokenWhileBusy = false;
            _stuck.Clear();
            _needsPlan = false;
            _plansAtOnce = false;
            _lastPlan = now;
            // The grids changed since the last listing, as the pair's cache saw, list again whatever woke it.
            var changes = _cache.ChangesAt(now);
            var isChanged = changes != _plannedUnder;
            _plannedUnder = changes;
            _blocked = 0;
            _sleepsUntil = TimeSpan.Zero;
            _idleUntil = TimeSpan.Zero;
            _plan.Clear();
            UnpromiseAll();
            _next = 0;
            // A construct whose grids changed since its listing is listed again too, transfer or not.
            var relists = !_listsAsBefore || !_hasListed || isChanged
                || (_fromConstruct != null && _fromConstruct.Generation != _fromGeneration) || (_toConstruct != null && _toConstruct.Generation != _toGeneration);
            // So is one regrouped into another record meanwhile: its new record is listed by this one from the start.
            relists |= _network.ConstructOf(From.Connector) != _fromConstruct || _network.ConstructOf(To.Connector) != _toConstruct;
            // And a listing older than a sweep, as an idle record's, which watched no grid events: blocks built meanwhile are listed.
            relists |= now - _listedAt >= SweepPeriod;
            if (relists)
            {
                From.Refresh();
                To.Refresh();
                _hasListed = true;
                _listedAt = now;
            }

            _listsAsBefore = false;
            _cache.Ready(From, To);
            Attach(relists);
            // Listed under the constructs' grids as they are now: a regroup after this lists again, whoever relists first.
            if (relists)
            {
                _fromGeneration = _fromConstruct.Generation;
                _toGeneration = _toConstruct.Generation;
            }

            // Each construct counts every type in one pass, shared by every record on it until a transfer changes what it holds.
            foreach (var what in _fromConstruct.HeldTypes())
                Plan(what);
            // Gases are in the tanks joined to the connector, counted live as they are planned, not among the construct's items.
            foreach (var gas in From.GasesHeld())
                Plan(gas);
            return true;
        }

        // Plans what, where the lists let some of it move this way now.
        void Plan(MyDefinitionId what)
        {
            var amount = Amount(what);
            if (amount >= Floor(what) && !_network.IsLooped(this, what)
                // Its own two connectors judged too, as the stage 3 rule, whatever the network has listed.
                && !TransferRules.MovesBothWays(From.Connector.Setup, To.Connector.Setup, what, _kindOf(what)))
            {
                _plan.Add(what);
                PromiseOf(what, amount);
            }
        }

        // The least worth moving of what: one counted item, a hundredth of a kilogram, or a total's last crumb.
        double Floor(MyDefinitionId what)
        {
            var kind = _kindOf(what);
            if (kind == ItemKind.Gas)
                return LeastLitres;
            return ItemKinds.IsCounted(kind) ? 1 : IsCrumbOfTotal(what) ? ConnectorSetup.LeastAmount : NoiseFloor;
        }

        // Whether a total on either side has only a crumb left of what: below the noise floor, so its last remainder moves.
        bool IsCrumbOfTotal(MyDefinitionId what) => IsCrumb(From.Connector.Setup.Offers.Find(what)) || IsCrumb(To.Connector.Setup.Requests.Find(what));

        static bool IsCrumb(TransferEntry entry) => entry != null && entry.Limit == EntryLimit.Total && entry.Amount < NoiseFloor;

        // What the lists allow of what now, from live counts less what other records have promised: what they will take out of
        // the giving side is no longer its to give, and what they will put into the taking side counts as had. What the taking
        // side has promised out still counts as its own until it leaves, so a promise out that fails never leaves it above a
        // stock level; a transfer out of it wakes the records filling it.
        double Amount(MyDefinitionId what)
        {
            if (_fromConstruct == null || _toConstruct == null)
                return 0;
            // Others' promises only: this record's own are what it is still to move.
            var mine = Remaining(what);
            var kind = _kindOf(what);
            // A gas in the tanks joined to each side's connector, counted live: a count is one look at each tank.
            if (kind == ItemKind.Gas)
            {
                var gasHeld = From.GasHeld(what) - (_fromConstruct.Out(what) - mine);
                var gasHad = To.GasHeld(what) + (_toConstruct.In(what) - mine);
                return TransferRules.Amount(From.Connector.Setup, To.Connector.Setup, what, kind, Math.Max(0, gasHeld), Math.Max(0, gasHad),
                    From.GasCapacity(what), To.GasCapacity(what));
            }

            var held = _fromConstruct.Count(what) - (_fromConstruct.Out(what) - mine);
            var had = _toConstruct.Count(what) + (_toConstruct.In(what) - mine);
            return TransferRules.Amount(From.Connector.Setup, To.Connector.Setup, what, kind, Math.Max(0, held), Math.Max(0, had));
        }

        // One transfer of what, at most amount: from the first inventory holding it, by the tiers, to the first that takes it
        // and was not refused lately. A transfer that moves nothing where the destination has room is the game's conveyor
        // check refusing, and is remembered. Returns false if no pair of inventories is left to try.
        bool MoveSome(MyDefinitionId what, double amount, TimeSpan now)
        {
            // The least worth looking for room for and taking from, so a nearly full target is never taken for a refusing one.
            var unit = (MyFixedPoint)Floor(what);
            foreach (var source in From.TakeFrom)
            {
                // A block ground down since the last listing is passed over: its inventory goes with it.
                if (ConstructSide.IsGone(source) || !ConveyorUse.IsOn(source))
                    continue;
                var index = IndexOf(source, what, unit);
                if (index < 0)
                    continue;
                foreach (var target in To.PutInto)
                {
                    if (target == source || ConstructSide.IsGone(target) || !ConveyorUse.IsOn(target) || _cache.IsRefused(source, target, what, now) || !target.CanItemsBeAdded(unit, what))
                        continue;
                    var stack = (double)source.GetItemAt(index).Value.Amount;
                    var before = (double)source.GetItemAmount(what);
                    var tried = (MyFixedPoint)Math.Min(amount, stack);
                    // Less than the game can move, through rounding: nothing to try, and no refusal to learn.
                    if ((double)tried <= 0)
                        continue;
                    var counts = _network.Counts;
                    counts.Transfers++;
                    var started = System.Diagnostics.Stopwatch.GetTimestamp();
                    source.TransferItemTo(target, index, amount: tried, checkConnection: true);
                    var took = System.Diagnostics.Stopwatch.GetTimestamp() - started;
                    counts.TransferTicks += took;
                    counts.LongestTransferTicks = Math.Max(counts.LongestTransferTicks, took);
                    var moved = before - (double)source.GetItemAmount(what);
                    // The counts change by what moved, not made again: a count is a pass over every inventory of a construct,
                    // which at a large base costs more than the transfers of a tick together (performance game test,
                    // 2026-11-26). What others move is seen as the counts are made again, each tick.
                    _fromConstruct.Moved(what, -moved);
                    _toConstruct.Moved(what, moved);
                    if (moved > 0)
                    {
                        // What is left of the promise; below what is worth moving, it is kept no more.
                        var left = Remaining(what) - moved;
                        if (left >= Floor(what))
                            PromiseOf(what, left);
                        else
                            Unpromise(what);
                        _moved(this);
                    }

                    CountDown(what, moved);
                    // The game moves what part fits, and the target had room for a unit: nothing moved is the conveyor check refusing.
                    if (moved <= 0)
                        _cache.Refuse(source, target, what, now);
                    return true;
                }
            }

            return false;
        }

        // Totals count down by exactly what moved, on both sides, so none is ever sent twice. One used up goes from its list,
        // which changes what the lists allow: told as such, so every record on the connector plans again.
        void CountDown(MyDefinitionId what, double moved)
        {
            var kind = _kindOf(what);
            if (TransferRules.CountDown(From.Connector.Setup.Offers, what, kind, moved))
                _counted(From.Connector, From.Connector.Setup.Offers.Find(what) == null);
            if (TransferRules.CountDown(To.Connector.Setup.Requests, what, kind, moved))
                _counted(To.Connector, To.Connector.Setup.Requests.Find(what) == null);
        }

        // What one gas step came to.
        enum GasStep
        {
            // Gas moved.
            Moved,

            // Gas and room are there, but every tank able to give or take has used its pace this tick.
            Paced,

            // No joined tank able to give holds any, or none able to take has room.
            Nowhere
        }

        readonly List<KeyValuePair<IMyGasTank, double>> _givers = new List<KeyValuePair<IMyGasTank, double>>();
        readonly List<KeyValuePair<IMyGasTank, double>> _takers = new List<KeyValuePair<IMyGasTank, double>>();

        // One tick's gas of what, at most amount: out of every joined tank on the giving side able to give it, into every one on
        // the taking side able to take it, each within the game's pace (Mal, 2026-11-27: "we will mirror the _game._"), shared in
        // proportion to what each may give or take now. The same litres leave as arrive. Each level is set with updateSync on,
        // as the game sets its own tanks' on the server, which reaches every player once it changes by a ten-thousandth of the tank.
        GasStep MoveGas(MyDefinitionId what, double amount)
        {
            var flows = _network.Tanks;
            _givers.Clear();
            _takers.Clear();
            double mayGive = 0, mayTake = 0;
            bool hasGas = false, hasRoom = false;
            foreach (var tank in From.Tanks)
            {
                if (TankUse.GasOf(tank) != what || !TankUse.Gives(tank, what))
                    continue;
                var held = TankUse.Held(tank);
                if (held <= 0)
                    continue;
                hasGas = true;
                var share = Math.Min(held, flows.MayGive(tank));
                if (share <= 0)
                    continue;
                _givers.Add(new KeyValuePair<IMyGasTank, double>(tank, share));
                mayGive += share;
            }

            foreach (var tank in To.Tanks)
            {
                if (TankUse.GasOf(tank) != what || !TankUse.Takes(tank, what))
                    continue;
                var room = tank.Capacity - TankUse.Held(tank);
                if (room <= 0)
                    continue;
                hasRoom = true;
                var share = Math.Min(room, flows.MayTake(tank));
                if (share <= 0)
                    continue;
                _takers.Add(new KeyValuePair<IMyGasTank, double>(tank, share));
                mayTake += share;
            }

            if (!hasGas || !hasRoom)
                return GasStep.Nowhere;
            var moved = Math.Min(amount, Math.Min(mayGive, mayTake));
            if (moved <= 0)
                return GasStep.Paced;
            var counts = _network.Counts;
            counts.GasSteps++;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (var giver in _givers)
            {
                var tank = giver.Key;
                tank.ChangeFilledRatio(Math.Max(0, (TankUse.Held(tank) - giver.Value / mayGive * moved) / tank.Capacity), true);
                flows.Gave(tank);
            }

            foreach (var taker in _takers)
            {
                var tank = taker.Key;
                tank.ChangeFilledRatio(Math.Min(1, (TankUse.Held(tank) + taker.Value / mayTake * moved) / tank.Capacity), true);
                flows.Took(tank);
            }

            counts.TransferTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            var left = Remaining(what) - moved;
            if (left >= Floor(what))
                PromiseOf(what, left);
            else
                Unpromise(what);
            _moved(this);
            CountDown(what, moved);
            return GasStep.Moved;
        }

        // The first stack of what holding at least a unit: a dust-sized remainder would move nothing, and read as a refusal.
        static int IndexOf(IMyInventory inventory, MyDefinitionId what, MyFixedPoint unit)
        {
            for (var i = 0; i < inventory.ItemCount; i++)
            {
                var item = inventory.GetItemAt(i);
                if (item.HasValue && (MyDefinitionId)item.Value.Type == what && item.Value.Amount >= unit)
                    return i;
            }

            return -1;
        }
    }
}
