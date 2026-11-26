using System.Collections.Generic;
using VRage.Game;
using VRage.Game.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>One construct the moves work with: the grids the game joins by rotors, hinges and pistons, never by connectors.</summary>
    /// <remarks>
    ///     The source of every move is a construct, not a connector (Mal, 2026-11-24), so what a construct holds and what is
    ///     promised out of it and into it are kept here, once, for every move touching it: counted at most once until a move
    ///     changes it, and reserved by running totals, so a station serving many ships promises its spare once and finds what
    ///     is promised in one lookup.
    /// </remarks>
    public class Construct
    {
        readonly Dictionary<MyDefinitionId, double> _out = new Dictionary<MyDefinitionId, double>();
        readonly Dictionary<MyDefinitionId, double> _in = new Dictionary<MyDefinitionId, double>();
        ConstructSide _lister;

        /// <summary>Initializes the record for the construct the game groups as <paramref name="group" />.</summary>
        public Construct(IMyGridGroupData group)
        {
            Group = group;
        }

        /// <summary>The game's group of the construct's grids.</summary>
        public IMyGridGroupData Group { get; }

        /// <summary>The moves taking from the construct.</summary>
        public readonly List<MoveJob> Giving = new List<MoveJob>();

        /// <summary>The moves putting into the construct.</summary>
        public readonly List<MoveJob> Taking = new List<MoveJob>();

        /// <summary>Returns true while a move still takes from or puts into the construct.</summary>
        public bool IsUsed => Giving.Count > 0 || Taking.Count > 0;

        /// <summary>Counts by <paramref name="side" />, one connector's listing of the construct's inventories, which every listing of it shares.</summary>
        public void ListedBy(ConstructSide side, bool isFresh)
        {
            // The listing counted by stays while it is current, so a station many moves share is counted once; a listing just made
            // takes over, and one not made afresh only where there is none.
            if (_lister != null && !isFresh)
                return;
            if (_lister != side)
                side.ForgetCounts();
            _lister = side;
            if (isFresh)
                _isListerStale = false;
        }

        /// <summary>Notes that the construct's grids changed: its listing is made again as it next counts.</summary>
        public void Regrouped()
        {
            _isListerStale = _lister != null;
            Generation++;
        }

        /// <summary>How many times the construct's grids have changed: a move listed under an older one lists again.</summary>
        public int Generation { get; private set; }

        /// <summary>When the construct's moves were last woken for promises let go on it; zero before.</summary>
        public System.TimeSpan FreedAt { get; set; }

        /// <summary>Stops counting by <paramref name="side" />, whose move has let go of the construct: another move's listing takes over.</summary>
        public void Unlisted(ConstructSide side)
        {
            if (_lister != side)
                return;
            _lister = Giving.Count > 0 ? Giving[0].From : Taking.Count > 0 ? Taking[0].To : null;
            // That listing may be as old as its move's last normalizing, an idle one's long ago: listed again as it next counts,
            // not here, which a move ending, failed perhaps, reaches.
            _isListerStale = _lister != null;
        }

        /// <summary>Returns how much of <paramref name="what" /> the construct holds, counted in one pass until the counts are forgotten.</summary>
        public double Count(MyDefinitionId what)
        {
            Relist();
            return _lister?.Count(what) ?? 0;
        }

        bool _isListerStale;

        // A listing handed over is listed again before it counts.
        void Relist()
        {
            if (!_isListerStale)
                return;
            _isListerStale = false;
            // The listing counted by must still be of this construct: after a split its connector may be on the part that left.
            if (_lister != null && Group != null && !IsOf(_lister))
            {
                _lister = null;
                foreach (var move in Giving)
                {
                    if (IsOf(move.From))
                    {
                        _lister = move.From;
                        break;
                    }
                }

                if (_lister == null)
                {
                    foreach (var move in Taking)
                    {
                        if (IsOf(move.To))
                        {
                            _lister = move.To;
                            break;
                        }
                    }
                }
            }

            _lister?.Refresh();
        }

        // Whether the side's connector is on this construct, as the game groups its grids now.
        bool IsOf(ConstructSide side) => Sandbox.ModAPI.MyAPIGateway.GridGroups.GetGridGroup(GridLinkTypeEnum.Mechanical, side.Connector.Block.CubeGrid) == Group;

        /// <summary>The types the construct holds, counting them all first where they are not counted.</summary>
        public IReadOnlyList<MyDefinitionId> HeldTypes()
        {
            Relist();
            if (_lister == null)
                return new MyDefinitionId[0];
            _lister.CountIfNeeded();
            return _lister.HeldTypes;
        }

        /// <summary>Changes the construct's count of <paramref name="what" /> by <paramref name="change" />, as a transfer the mod made changed it.</summary>
        public void Moved(MyDefinitionId what, double change) => _lister?.Moved(what, change);

        /// <summary>Returns how much of <paramref name="what" /> moves have promised to take out of the construct and not taken yet.</summary>
        public double Out(MyDefinitionId what)
        {
            double reserved;
            return _out.TryGetValue(what, out reserved) ? reserved : 0;
        }

        /// <summary>Returns how much of <paramref name="what" /> moves have promised to put into the construct and not put yet.</summary>
        public double In(MyDefinitionId what)
        {
            double reserved;
            return _in.TryGetValue(what, out reserved) ? reserved : 0;
        }

        /// <summary>Changes what is promised out of the construct by <paramref name="change" />.</summary>
        public void ReserveOut(MyDefinitionId what, double change) => Add(_out, what, change);

        /// <summary>Changes what is promised into the construct by <paramref name="change" />.</summary>
        public void ReserveIn(MyDefinitionId what, double change) => Add(_in, what, change);

        // A total near nothing is dropped, so sums of doubles leave no dust behind.
        static void Add(Dictionary<MyDefinitionId, double> totals, MyDefinitionId what, double change)
        {
            double total;
            totals.TryGetValue(what, out total);
            total += change;
            if (total > 0.0000001)
                totals[what] = total;
            else
                totals.Remove(what);
        }
    }
}
