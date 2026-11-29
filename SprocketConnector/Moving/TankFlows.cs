using System;
using System.Collections.Generic;
using Sandbox.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>How much gas each tank may still give or take by the mod's moves, at the game's own pace, shared by every move.</summary>
    /// <remarks>
    ///     The game fills a tank by at most 5% of its capacity a second, and a tank gives no faster (its sources, 2026-11-27;
    ///     Mal: "If yes, then I'm happy with that"). A tank not moved for some ticks may take the ticks it missed, up to a
    ///     second's worth, so a move visited less than every tick keeps the pace. Frames are the game's gameplay frames.
    /// </remarks>
    public class TankFlows
    {
        /// <summary>The share of a tank's capacity it may give or take in a second.</summary>
        public const double ShareOfCapacityPerSecond = 0.05;

        const int TicksPerSecond = 60;

        // How often entries for tanks not moved in a second are let go, so the record holds only tanks moving now.
        const int PruneEvery = 600;

        readonly Dictionary<IMyGasTank, int> _gaveAt = new Dictionary<IMyGasTank, int>();
        readonly Dictionary<IMyGasTank, int> _tookAt = new Dictionary<IMyGasTank, int>();
        readonly List<IMyGasTank> _old = new List<IMyGasTank>();
        int _prunedAt;

        /// <summary>Returns how many litres <paramref name="tank" /> may give now, before its contents are looked at.</summary>
        public double MayGive(IMyGasTank tank) => Allowed(_gaveAt, tank);

        /// <summary>Returns how many litres <paramref name="tank" /> may take now, before its room is looked at.</summary>
        public double MayTake(IMyGasTank tank) => Allowed(_tookAt, tank);

        /// <summary>Notes that <paramref name="tank" /> gave this tick, using what it may give until more ticks pass.</summary>
        public void Gave(IMyGasTank tank) => _gaveAt[tank] = Frame;

        /// <summary>Notes that <paramref name="tank" /> took this tick, using what it may take until more ticks pass.</summary>
        public void Took(IMyGasTank tank) => _tookAt[tank] = Frame;

        static int Frame => MyAPIGateway.Session.GameplayFrameCounter;

        double Allowed(Dictionary<IMyGasTank, int> movedAt, IMyGasTank tank)
        {
            Prune();
            int at;
            var ticks = movedAt.TryGetValue(tank, out at) ? Math.Min(TicksPerSecond, Frame - at) : 1;
            return ticks <= 0 ? 0 : tank.Capacity * ShareOfCapacityPerSecond * ticks / TicksPerSecond;
        }

        void Prune()
        {
            var frame = Frame;
            if (frame - _prunedAt < PruneEvery)
                return;
            _prunedAt = frame;
            Prune(_gaveAt, frame);
            Prune(_tookAt, frame);
        }

        void Prune(Dictionary<IMyGasTank, int> movedAt, int frame)
        {
            _old.Clear();
            foreach (var entry in movedAt)
            {
                if (frame - entry.Value >= TicksPerSecond)
                    _old.Add(entry.Key);
            }

            foreach (var tank in _old)
                movedAt.Remove(tank);
        }
    }
}
