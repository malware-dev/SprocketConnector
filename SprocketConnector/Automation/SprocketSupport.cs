using System;
using Sandbox.ModAPI;
using VRage.Utils;
using Sprocket.ModSupport;
using SprocketConnector.Moving;

namespace SprocketConnector.Automation
{
    /// <summary>The connector's values, Push and Pull as awaitable actions, and its docking signals, registered with Sprocket for its programs.</summary>
    /// <remarks>
    ///     The namespace and every id are stored in players' programs: none of them changes once released. Sprocket runs a mod's
    ///     members on the server, where every move is.
    /// </remarks>
    public class SprocketSupport : IDisposable
    {
        static readonly SprocketFailure NotDocked = new SprocketFailure("not_docked", Texts.Id("SprocketConnector.Sprocket.NotDocked"));
        static readonly SprocketFailure Undocked = new SprocketFailure("undocked", Texts.Id("SprocketConnector.Sprocket.Undocked"));
        static readonly SprocketFailure Trading = new SprocketFailure("trading", Texts.Id("SprocketConnector.Sprocket.Trading"));
        static readonly SprocketFailure NothingListed = new SprocketFailure("nothing_listed", Texts.Id("SprocketConnector.Sprocket.NothingListed"));
        static readonly SprocketFailure StoppedElsewhere = new SprocketFailure("stopped_elsewhere", Texts.Id("SprocketConnector.Sprocket.StoppedElsewhere"));

        static readonly MyStringId Resting = Texts.Id("SprocketConnector.Sprocket.Resting");

        readonly IDisposable _registration;
        readonly Func<ConnectorSession> _session;
        SprocketSignal _docked;
        SprocketSignal _undocked;
        SprocketSignal _exchanged;
        MoveJobs _watched;

        /// <summary>Registers with Sprocket, which is described the connectors once it answers, reaching the running session through <paramref name="session" />.</summary>
        /// <remarks>Made in the session's <c>LoadData</c> and disposed in its <c>UnloadData</c>; in a world without Sprocket nothing more happens.</remarks>
        public SprocketSupport(Func<ConnectorSession> session)
        {
            _session = session;
            _registration = SprocketModSupport.Register(new SprocketMod { Namespace = "malware.connector_exchange", Name = "Malware's Connector Exchange", Author = "Malware" }, Describe);
        }

        /// <summary>Raises the signals for the moves of <paramref name="jobs" />, the server's.</summary>
        public void Watch(MoveJobs jobs)
        {
            _watched = jobs;
            jobs.PairDocked += PairDocked;
            jobs.PairUndocked += PairUndocked;
            jobs.Exchanged += Exchanged;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_watched != null)
            {
                _watched.PairDocked -= PairDocked;
                _watched.PairUndocked -= PairUndocked;
                _watched.Exchanged -= Exchanged;
                _watched = null;
            }

            _registration.Dispose();
        }

        void PairDocked(DockedPair pair) => RaiseOnBoth(_docked, pair.A, pair.B);

        void PairUndocked(DockedPair pair) => RaiseOnBoth(_undocked, pair.A, pair.B);

        void Exchanged(MoveJob record) => RaiseOnBoth(_exchanged, record.From.Connector, record.To.Connector);

        static void RaiseOnBoth(SprocketSignal signal, ConnectorBlock a, ConnectorBlock b)
        {
            if (signal == null)
                return;
            signal.Raise(a.Block);
            signal.Raise(b.Block);
        }

        void Describe(SprocketModBuilder api)
        {
            var connector = api.Block("MyObjectBuilder_ShipConnector").InGroup(Texts.Id("SprocketConnector.Sprocket.Group"));
            connector.Whitelist("DockedConstruct")
                .Named(Texts.Id("SprocketConnector.Sprocket.DockedConstruct"), Texts.Id("SprocketConnector.Sprocket.DockedConstructTip"));
            connector.Whitelist("ConnectorExchange_Automatic")
                .Named(Texts.Id("SprocketConnector.Sprocket.Automatic"), Texts.Id("SprocketConnector.Sprocket.AutomaticTip"))
                .Reading(Texts.Id("SprocketConnector.Sprocket.AutomaticOn"), Texts.Id("SprocketConnector.Sprocket.AutomaticOff"));
            connector.Whitelist("ConnectorExchange_KeepClear")
                .Named(Texts.Id("SprocketConnector.Sprocket.KeepClear"), Texts.Id("SprocketConnector.Sprocket.KeepClearTip"))
                .Reading(Texts.Id("SprocketConnector.Sprocket.KeepClearOn"), Texts.Id("SprocketConnector.Sprocket.KeepClearOff"));
            connector.Text("setup_group", SetupGroupOf)
                .Named(Texts.Id("SprocketConnector.Sprocket.SetupGroup"), Texts.Id("SprocketConnector.Sprocket.SetupGroupTip"));
            connector.Flag("is_exchanging", IsExchanging)
                .Named(Texts.Id("SprocketConnector.Sprocket.Exchanging"), Texts.Id("SprocketConnector.Sprocket.ExchangingTip"))
                .Reading(Texts.Id("SprocketConnector.Sprocket.ExchangingOn"), Texts.Id("SprocketConnector.Sprocket.ExchangingOff"));
            connector.Awaitable("push", block => Press(block, MoveDirection.Push))
                .Named(Texts.Id("SprocketConnector.Sprocket.Push"), Texts.Id("SprocketConnector.Sprocket.PushTip"));
            connector.Awaitable("pull", block => Press(block, MoveDirection.Pull))
                .Named(Texts.Id("SprocketConnector.Sprocket.Pull"), Texts.Id("SprocketConnector.Sprocket.PullTip"));
            _docked = connector.DefineSignal("docked")
                .Named(Texts.Id("SprocketConnector.Sprocket.Docked"), Texts.Id("SprocketConnector.Sprocket.DockedTip"));
            _undocked = connector.DefineSignal("undocked")
                .Named(Texts.Id("SprocketConnector.Sprocket.UndockedSignal"), Texts.Id("SprocketConnector.Sprocket.UndockedSignalTip"));
            _exchanged = connector.DefineSignal("exchange_done")
                .Named(Texts.Id("SprocketConnector.Sprocket.ExchangeDone"), Texts.Id("SprocketConnector.Sprocket.ExchangeDoneTip"));
        }

        // The connector's setup group, by the spelling it shows. A player's machine knows each connector's group by name only.
        static string SetupGroupOf(IMyTerminalBlock block)
        {
            var mine = ConnectorBlock.Of(block);
            return mine?.Group?.Name ?? mine?.GroupName ?? "";
        }

        // A field, kept by the server and told to every player, so the editor shows it on a player's machine too.
        static bool IsExchanging(IMyTerminalBlock block) => ConnectorBlock.Of(block)?.IsExchanging ?? false;

        // Presses Push or Pull and ends the task as the press ends: done once it has moved what it could, stuck while it rests
        // with nothing it can move now, conflicted where something else stopped the press. Stopped by Sprocket, the press stops.
        SprocketTask Press(IMyTerminalBlock block, MoveDirection direction)
        {
            var connector = ConnectorBlock.Of(block);
            var record = connector == null ? null : _session()?.Actions?.Start(connector, direction);
            if (record == null)
                return SprocketTask.Failed(NotDocked);

            // A press only marks its record due: the record first steps on a later tick, so a press never ends before these
            // handlers listen.
            var task = new SprocketTask();
            Action<MoveJob, PressEnd> ended = (pressed, end) =>
            {
                switch (end)
                {
                    case PressEnd.Done:
                        task.Complete();
                        break;
                    case PressEnd.Undocked:
                        task.Fail(Undocked);
                        break;
                    case PressEnd.Trading:
                        task.Fail(Trading);
                        break;
                    case PressEnd.NothingListed:
                        task.Fail(NothingListed);
                        break;
                    default:
                        task.Conflicted(StoppedElsewhere);
                        break;
                }
            };
            Action<MoveJob, bool> rested = (pressed, isResting) =>
            {
                if (isResting)
                    task.Stuck(Resting);
                else
                    task.Stuck(null);
            };
            record.PressEnded += ended;
            record.PressRested += rested;
            task.Ended(() =>
            {
                record.PressEnded -= ended;
                record.PressRested -= rested;
            });
            task.Cancelling += stop =>
            {
                task.Cancel();
                record.Unpress();
            };
            return task;
        }
    }
}
