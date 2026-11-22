using System;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI;
using SprocketConnector.Setup;
using VRage;
using VRage.Game.Components;
using VRage.Game.Entity;
using VRage.ModAPI;
using VRage.ObjectBuilders;

namespace SprocketConnector
{
    /// <summary>The mod's part of a connector: its transfer setup, kept in the block's storage.</summary>
    [MyEntityComponentDescriptor(typeof(MyObjectBuilder_ShipConnector), false)]
    public class ConnectorBlock : MyGameLogicComponent
    {
        // Registered in Content/Data/EntityComponents.sbc. A persisted key: it never changes once released.
        static readonly Guid StorageKey = new Guid("3b0db6b6-83c5-4e8a-bf15-c59fe50052df");

        bool _hasReadStorage;
        bool _isWatched;
        MyInventoryBase _inventory;

        /// <summary>The connector block.</summary>
        public IMyShipConnector Block { get; private set; }

        /// <summary>The connector's transfer setup; empty until the block's storage has been read.</summary>
        public readonly ConnectorSetup Setup = new ConnectorSetup();

        /// <summary>Returns the mod's part of <paramref name="block" />, or null where it is not a connector.</summary>
        public static ConnectorBlock Of(IMyTerminalBlock block) => block?.GameLogic?.GetAs<ConnectorBlock>();

        /// <inheritdoc />
        public override void Init(MyObjectBuilder_EntityBase objectBuilder)
        {
            Block = (IMyShipConnector)Entity;
            NeedsUpdate |= MyEntityUpdateEnum.BEFORE_NEXT_FRAME;
        }

        /// <inheritdoc />
        public override void UpdateOnceBeforeFrame()
        {
            ConnectorSession.Instance?.AddControls();
            ReadStorage();
            // The server does the moving: it hears the connector lock and items land in it.
            if (!MyAPIGateway.Session.IsServer || (Block.CubeGrid as MyCubeGrid)?.Projector != null)
                return;
            _isWatched = true;
            Block.IsConnectedChanged += LockChanged;
            _inventory = Block.GetInventory(0) as MyInventoryBase;
            if (_inventory != null)
                _inventory.ContentsChanged += ItemsChanged;
            // Items already in it, as the world loads, are moved on too.
            if (Setup.KeepsClear && _inventory != null && _inventory.GetItemsCount() > 0)
                ConnectorSession.Instance?.Jobs?.KeepClear(this);
            // Locked already as the world loads: no exchange, as it was made when it locked.
        }

        void LockChanged(IMyShipConnector connector) => ConnectorSession.Instance?.Jobs?.LockChanged(this);

        // The game raises no ContentsAdded for items a mod adds (seen in the game test, 2026-11-22), so any change wakes the job,
        // which finds nothing to do where items only left. Under Collect all the job rests and looks again, so turning it
        // off, which raises nothing, still clears.
        void ItemsChanged(MyInventoryBase inventory)
        {
            if (Setup.KeepsClear && inventory.GetItemsCount() > 0)
                ConnectorSession.Instance?.Jobs?.KeepClear(this);
        }

        /// <summary>Reads the setup saved in the block's storage, the first time it is called; returns true if the setup has been read.</summary>
        /// <remarks>
        ///     Called on the block's first update, and by the server before it tells anyone the setup, which may be asked for
        ///     before that update. A projection never reads its storage, so building it keeps the blueprint's setup.
        /// </remarks>
        public bool ReadStorage()
        {
            if (_hasReadStorage)
                return true;
            // Told by its projector, not by missing physics, which a pasted or streamed grid may also lack on its first frame.
            if ((Block.CubeGrid as MyCubeGrid)?.Projector != null)
                return false;

            // Made here, as adding it from IsSerialized changes the component list the game is saving from, which aborts the save.
            if (Block.Storage == null)
                Block.Storage = new MyModStorageComponent();
            string saved;
            if (Block.Storage.TryGetValue(StorageKey, out saved))
                Setup.Read(saved);
            _hasReadStorage = true;
            return true;
        }

        /// <inheritdoc />
        public override void Close()
        {
            if (_isWatched)
            {
                _isWatched = false;
                Block.IsConnectedChanged -= LockChanged;
                if (_inventory != null)
                    _inventory.ContentsChanged -= ItemsChanged;
            }

            ConnectorSession.Instance?.ConnectorClosed(this);
            base.Close();
        }

        /// <inheritdoc />
        public override bool IsSerialized()
        {
            // Until the saved setup is read, Setup is empty, and writing it would wipe the blueprint's.
            if (_hasReadStorage)
            {
                if (Setup.IsEmpty)
                    Block.Storage.Remove(StorageKey);
                else
                    Block.Storage[StorageKey] = Setup.Write();
            }

            return base.IsSerialized();
        }
    }
}
