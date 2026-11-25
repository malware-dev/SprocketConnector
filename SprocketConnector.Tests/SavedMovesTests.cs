using System.Collections.Generic;
using SprocketConnector.Moving;
using Xunit;

namespace SprocketConnector.Tests
{
    public class SavedMovesTests
    {
        [Fact]
        public void MovesReadBackAsWritten()
        {
            var stored = ProtoRoundTrip.Of(SavedMoves.ToStored(new[] { new SavedMove(144115188075855873, -5), new SavedMove(7, 8) }));
            var moves = new List<SavedMove>();
            SavedMoves.FromStored(stored, moves);
            Assert.Equal(2, moves.Count);
            Assert.Equal(144115188075855873, moves[0].From);
            Assert.Equal(-5, moves[0].To);
            Assert.Equal(7, moves[1].From);
        }

        [Fact]
        public void NothingSavedReadsAsNoMoves()
        {
            var moves = new List<SavedMove> { new SavedMove(1, 2) };
            SavedMoves.FromStored(null, moves);
            Assert.Empty(moves);
            SavedMoves.FromStored(ProtoRoundTrip.Of(SavedMoves.ToStored(new SavedMove[0])), moves);
            Assert.Empty(moves);
        }
    }
}
