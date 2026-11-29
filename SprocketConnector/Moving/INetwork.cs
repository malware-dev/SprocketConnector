using VRage.Game;

namespace SprocketConnector.Moving
{
    /// <summary>The docked network the moves work in: its constructs, and which ways each type may go through it.</summary>
    public interface INetwork
    {
        /// <summary>Returns the record of the construct <paramref name="connector" /> is on, as the game groups its grids now.</summary>
        Construct ConstructOf(ConnectorBlock connector);

        /// <summary>
        ///     Returns true if <paramref name="what" /> could go round in a loop through <paramref name="move" />: from its
        ///     construct, through docked constructs whose lists each pass it on, and back. Such a type moves along no part of the
        ///     loop, so nothing goes round, or back and forth, for as long as the ships stay docked.
        /// </summary>
        bool IsLooped(MoveJob move, MyDefinitionId what);

        /// <summary>Notes that a move found its construct regrouped, so the loops are worked out again.</summary>
        void Regrouped();

        /// <summary>Notes that <paramref name="move" /> let go of promises it could not keep, so the other moves giving from its construct look again.</summary>
        void Freed(MoveJob move);

        /// <summary>Notes that a record of <paramref name="pair" /> found it no longer locked as it was, so the pair looks at itself at once.</summary>
        void Unlinked(DockedPair pair);

        /// <summary>The running counts of the work's costly steps.</summary>
        WorkCounts Counts { get; }

        /// <summary>The walks over constructs' blocks made this tick, which listings share.</summary>
        ConstructWalks Walks { get; }

        /// <summary>How much gas each tank may still give or take this tick, shared by every move.</summary>
        TankFlows Tanks { get; }
    }
}
