using System;
using System.Collections.Generic;
using System.Diagnostics;
using Mal.MdkModMixin.Network;
using Sandbox.ModAPI;
using SprocketConnector.Moving;
using VRage.Game.ModAPI;

namespace SprocketConnector.Admin
{
    /// <summary>Tells admins what the mod costs the server, each second while they watch, and changes the moving budget on their word.</summary>
    /// <remarks>
    ///     The server takes an ask only from a player the game ranks admin or higher; whether creative tools are on is known
    ///     only on the player's machine, which shows the button only then. On a server with a player of its own, that player
    ///     is told directly.
    /// </remarks>
    public class AdminDesk
    {
        // How many ticks the stats cover: a second at 60 a second.
        const int TicksTold = 60;

        readonly NetworkChannel _channel;
        readonly MoveJobs _jobs;
        readonly MovingSettings _settings;
        readonly HashSet<ulong> _watchers = new HashSet<ulong>();
        readonly List<ulong> _gone = new List<ulong>();
        bool _isWatchedHere;
        bool _isClosed;
        int _ticks;
        long _updateTicks;
        long _longestTicks;
        long _transfersBefore;
        long _limitedBefore;

        /// <summary>Initializes the desk on <paramref name="channel" />, which must carry the types <see cref="Carry" /> adds; <paramref name="jobs" /> and <paramref name="settings" /> are the server's, null elsewhere.</summary>
        public AdminDesk(NetworkChannel channel, MoveJobs jobs, MovingSettings settings)
        {
            _channel = channel;
            _jobs = jobs;
            _settings = settings;
            if (_jobs != null)
                _channel.ListenFor<AdminAsk>(HeardAsk);
            else
                _channel.ListenFor<AdminStats>(HeardStats);
        }

        /// <summary>Raised on an admin's machine as the server tells the stats of the last second, while <see cref="Watch" /> holds.</summary>
        public event Action<AdminStats> Told;

        /// <summary>Whether the local player may see the admin button: an admin, or higher, with creative tools on or in a creative world.</summary>
        /// <remarks>The game tells a mod nothing of creative tools but whether copy and paste is on, which is exactly while they are (as Sprocket and LINK judge it).</remarks>
        public static bool IsAllowed
        {
            get
            {
                var session = MyAPIGateway.Session;
                return session != null && session.PromoteLevel >= MyPromoteLevel.Admin && (session.EnableCopyPaste || session.CreativeMode);
            }
        }

        /// <summary>Adds the message types the desk sends to <paramref name="builder" />.</summary>
        public static NetworkChannel.Builder Carry(NetworkChannel.Builder builder) =>
            builder.UsingModel<AdminAsk>(AdminAsk.SizeOf, AdminAsk.Read, AdminAsk.Write)
                .UsingModel<AdminStats>(AdminStats.SizeOf, AdminStats.Read, AdminStats.Write);

        /// <summary>Stops listening, and asks nothing more of the server.</summary>
        public void Close()
        {
            _isClosed = true;
            if (_jobs != null)
                _channel.StopListeningFor<AdminAsk>(HeardAsk);
            else
                _channel.StopListeningFor<AdminStats>(HeardStats);
        }

        /// <summary>Asks to be told the stats each second, through <see cref="Told" />.</summary>
        public void Watch()
        {
            if (_isClosed)
                return;
            if (_jobs != null)
                _isWatchedHere = true;
            else
                _channel.SendToServer(new AdminAsk { Kind = AdminAsk.Watch }, true);
        }

        /// <summary>Asks to be told the stats no more.</summary>
        public void Leave()
        {
            if (_isClosed)
                return;
            if (_jobs != null)
                _isWatchedHere = false;
            else
                _channel.SendToServer(new AdminAsk { Kind = AdminAsk.Leave }, true);
        }

        /// <summary>Asks for moving to take <paramref name="milliseconds" /> of a tick, within its bounds, from now on and as the world next loads.</summary>
        public void AskBudget(double milliseconds)
        {
            if (_isClosed)
                return;
            if (_jobs != null)
                ChangeBudget(milliseconds);
            else
                _channel.SendToServer(new AdminAsk { Kind = AdminAsk.Budget, MillisecondsPerTick = milliseconds }, true);
        }

        /// <summary>Notes one update of the mod that took <paramref name="ticks" /> Stopwatch ticks, and tells the watching admins once a second; on the server, every tick.</summary>
        /// <remarks>Every tick so the second's longest update is known; with no admin watching it returns at once.</remarks>
        public void Timed(long ticks)
        {
            if (!_isWatchedHere && _watchers.Count == 0)
            {
                _ticks = 0;
                return;
            }

            var counts = _jobs.Counts;
            if (_ticks == 0)
            {
                _updateTicks = 0;
                _longestTicks = 0;
                _transfersBefore = counts.Transfers;
                _limitedBefore = counts.Limited;
            }

            _ticks++;
            _updateTicks += ticks;
            _longestTicks = Math.Max(_longestTicks, ticks);
            if (_ticks < TicksTold)
                return;
            var stats = new AdminStats
            {
                MillisecondsPerTick = _jobs.MillisecondsPerTick,
                AverageMilliseconds = (float)(Milliseconds(_updateTicks) / _ticks),
                LongestMilliseconds = (float)Milliseconds(_longestTicks),
                Ticks = _ticks,
                LimitedTicks = (int)(counts.Limited - _limitedBefore),
                Transfers = (int)(counts.Transfers - _transfersBefore),
                DockedPairs = _jobs.DockedPairs,
                ExchangingPairs = _jobs.ExchangingPairs()
            };
            _ticks = 0;
            Tell(stats);
        }

        static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        void Tell(AdminStats stats)
        {
            if (_isWatchedHere)
                Told?.Invoke(stats);
            // A player no longer an admin, or gone from the world, is told no more.
            _gone.Clear();
            foreach (var player in _watchers)
            {
                if (MayAdminister(player))
                    _channel.Send(stats, player, false);
                else
                    _gone.Add(player);
            }

            foreach (var player in _gone)
                _watchers.Remove(player);
        }

        void ChangeBudget(double milliseconds)
        {
            if (double.IsNaN(milliseconds) || double.IsInfinity(milliseconds))
                return;
            _settings.ChangeMillisecondsPerTick(milliseconds);
            _jobs.MillisecondsPerTick = _settings.MillisecondsPerTick;
        }

        static bool MayAdminister(ulong player) => MyAPIGateway.Session.GetUserPromoteLevel(player) >= MyPromoteLevel.Admin;

        void HeardAsk(ushort channelId, AdminAsk ask, ulong sender, bool fromServer)
        {
            if (!MayAdminister(sender))
                return;
            switch (ask.Kind)
            {
                case AdminAsk.Watch:
                    _watchers.Add(sender);
                    break;
                case AdminAsk.Leave:
                    _watchers.Remove(sender);
                    break;
                case AdminAsk.Budget:
                    ChangeBudget(ask.MillisecondsPerTick);
                    break;
            }
        }

        void HeardStats(ushort channelId, AdminStats stats, ulong sender, bool fromServer)
        {
            if (fromServer && stats.Ticks > 0)
                Told?.Invoke(stats);
        }
    }
}
