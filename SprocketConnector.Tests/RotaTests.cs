using System.Collections.Generic;
using SprocketConnector.Moving;
using Xunit;

namespace SprocketConnector.Tests
{
    public class RotaTests
    {
        [Fact]
        public void AShiftIsDoneOnItsTickAndNoOther()
        {
            var rota = new Rota();
            var done = new List<int>();
            var tick = 0;
            var shift = new Shift(() => done.Add(tick));
            rota.At(shift, 5);
            for (tick = 1; tick <= 400; tick++)
                rota.Run(tick);
            Assert.Equal(new[] { 5 }, done);
            Assert.Equal(0, rota.Count);
        }

        [Fact]
        public void AShiftFarOffIsDoneOnItsTick()
        {
            var rota = new Rota();
            var done = new List<int>();
            var tick = 0;
            var shift = new Shift(() => done.Add(tick));
            rota.At(shift, 1850);
            for (tick = 1; tick <= 2000; tick++)
                rota.Run(tick);
            Assert.Equal(new[] { 1850 }, done);
        }

        [Fact]
        public void AShiftTakenOffIsNotDone()
        {
            var rota = new Rota();
            var isDone = false;
            var shift = new Shift(() => isDone = true);
            rota.At(shift, 3);
            rota.Leave(shift);
            for (var tick = 1; tick <= 200; tick++)
                rota.Run(tick);
            Assert.False(isDone);
            Assert.Equal(0, rota.Count);
        }

        [Fact]
        public void AShiftMovedIsDoneOnlyOnItsNewTick()
        {
            var rota = new Rota();
            var done = new List<int>();
            var tick = 0;
            var shift = new Shift(() => done.Add(tick));
            rota.At(shift, 10);
            rota.At(shift, 30);
            for (tick = 1; tick <= 200; tick++)
                rota.Run(tick);
            Assert.Equal(new[] { 30 }, done);
        }

        [Fact]
        public void AShiftForATickPassedIsDoneOnTheNext()
        {
            var rota = new Rota();
            var done = new List<int>();
            var tick = 0;
            var shift = new Shift(() => done.Add(tick));
            for (tick = 1; tick <= 50; tick++)
                rota.Run(tick);
            rota.At(shift, 20);
            for (tick = 51; tick <= 200; tick++)
                rota.Run(tick);
            Assert.Equal(new[] { 51 }, done);
        }

        [Fact]
        public void AShiftDoneCanPutItselfBack()
        {
            var rota = new Rota();
            var done = new List<int>();
            var tick = 0;
            Shift shift = null;
            shift = new Shift(() =>
            {
                done.Add(tick);
                rota.At(shift, tick + Rota.Places);
            });
            rota.At(shift, 7);
            for (tick = 1; tick <= 320; tick++)
                rota.Run(tick);
            Assert.Equal(new[] { 7, 107, 207, 307 }, done);
        }
    }
}
