using System.Collections.Generic;

namespace SprocketConnector.Moving
{
    /// <summary>The presses being carried out, as the text they are saved as with the world.</summary>
    /// <remarks>
    ///     Only which presses were under way is kept, never amounts: those are always counted afresh, so a press taken up again
    ///     plans from what the constructs hold then.
    /// </remarks>
    public static class SavedMoves
    {
        /// <summary>Returns <paramref name="moves" /> as text.</summary>
        public static string Write(IEnumerable<SavedMove> moves) => GameBinary.Pack(ToStored(moves));

        /// <summary>Reads the moves in <paramref name="text" /> into <paramref name="moves" />; text that does not read holds none.</summary>
        public static void Read(string text, List<SavedMove> moves) => FromStored(GameBinary.Unpack<StoredMoves>(text), moves);

        /// <summary>Returns <paramref name="moves" /> in their stored form.</summary>
        public static StoredMoves ToStored(IEnumerable<SavedMove> moves)
        {
            var stored = new StoredMoves { Moves = new List<StoredMoves.Move>() };
            foreach (var move in moves)
                stored.Moves.Add(new StoredMoves.Move { From = move.From, To = move.To });
            return stored;
        }

        /// <summary>Puts the moves <paramref name="stored" /> holds into <paramref name="moves" />, none where it is null.</summary>
        public static void FromStored(StoredMoves stored, List<SavedMove> moves)
        {
            moves.Clear();
            if (stored?.Moves == null)
                return;
            foreach (var move in stored.Moves)
            {
                if (move != null)
                    moves.Add(new SavedMove(move.From, move.To));
            }
        }
    }
}
