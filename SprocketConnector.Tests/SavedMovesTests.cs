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
            var text = SavedMoves.Write(new[] { new SavedMove(144115188075855873, -5, true), new SavedMove(7, 8, false) });
            var moves = new List<SavedMove>();
            Assert.Equal("", SavedMoves.Read(text, moves));
            Assert.Equal(2, moves.Count);
            Assert.Equal(144115188075855873, moves[0].From);
            Assert.Equal(-5, moves[0].To);
            Assert.True(moves[0].IsAutomatic);
            Assert.Equal(7, moves[1].From);
            Assert.False(moves[1].IsAutomatic);
        }

        [Theory]
        [InlineData("")]
        [InlineData("moves 1\n")]
        public void NothingSavedReadsAsNoMoves(string text)
        {
            var moves = new List<SavedMove> { new SavedMove(1, 2, true) };
            Assert.Equal("", SavedMoves.Read(text, moves));
            Assert.Empty(moves);
        }

        [Theory]
        [InlineData("moves 2\n1 2 auto\n")]
        [InlineData("moves 1\n1 2 sometimes\n")]
        [InlineData("moves 1\n1 auto\n")]
        public void AnythingElseReadsAsNoneAndSaysWhy(string text)
        {
            var moves = new List<SavedMove>();
            Assert.NotEqual("", SavedMoves.Read(text, moves));
            Assert.Empty(moves);
        }
    }
}
