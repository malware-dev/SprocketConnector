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
    /// <summary>The mod's part of a connector: its setup group, its switches, and the group's lists where it keeps them, in the block's storage.</summary>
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

        readonly ConnectorSetup _own = new ConnectorSetup();
        bool _hasOwnLists;

        /// <summary>The lists the connector moves by: on the server its group's, shared with every connector of it; elsewhere the copy last told.</summary>
        /// <remarks>Empty until the block's storage has been read.</remarks>
        public ConnectorSetup Setup => Group?.Setup ?? _own;

        /// <summary>The connector's setup group, by name.</summary>
        public string GroupName = GroupNames.Default;

        /// <summary>The connector's setup group on the server, as last sorted; null elsewhere, and before the first sorting.</summary>
        public SetupGroup Group;

        /// <summary>The lists the connector holds itself: read from its storage, or told by the server; on the server, a group not yet sorted takes them.</summary>
        public ConnectorSetup OwnLists => _own;

        /// <summary>Whether whatever lands in the connector's own inventory is moved on to a nearby inventory of its construct; on unless turned off.</summary>
        public bool KeepsClear = true;

        /// <summary>Whether the connector exchanges by itself while locked; on unless turned off.</summary>
        public bool IsAutomatic = true;

        /// <summary>Whether items or gas are moving across the connector: worked out on the server, and told to every player.</summary>
        public bool IsExchanging;

        /// <summary>The construct docked to the connector, on every machine; null before the block's first update.</summary>
        public DockedConstruct Docked { get; private set; }

        /// <summary>The setup's view last sent by the server for the setup screen; null before.</summary>
        public SetupView View;

        /// <summary>Returns whether <paramref name="which" /> is on.</summary>
        public bool Get(SetupSwitch which) => which == SetupSwitch.KeepClear ? KeepsClear : IsAutomatic;

        /// <summary>Turns <paramref name="which" /> on or off.</summary>
        public void Set(SetupSwitch which, bool on)
        {
            if (which == SetupSwitch.KeepClear)
                KeepsClear = on;
            else
                IsAutomatic = on;
        }

        /// <summary>Returns what the connector stores: its group, its switches, and the group's lists where it is the group's hero.</summary>
        public StoredSetup ToStored()
        {
            var keepsLists = Group != null ? Group.Hero == this && !Group.Setup.IsEmpty : _hasOwnLists;
            var stored = keepsLists ? Setup.ToStored() : new StoredSetup();
            stored.Group = GroupNames.IsDefault(GroupName) ? null : GroupName;
            stored.IsKeepClearOff = !KeepsClear;
            stored.IsManual = !IsAutomatic;
            return stored;
        }

        /// <summary>Takes what <paramref name="stored" /> holds as the connector's: its group, its switches, and lists where it holds them.</summary>
        public void Load(StoredSetup stored)
        {
            GroupName = GroupNames.Clean(stored?.Group);
            KeepsClear = !(stored?.IsKeepClearOff ?? false);
            IsAutomatic = !(stored?.IsManual ?? false);
            _hasOwnLists = stored != null && (stored.Offers != null || stored.Requests != null);
            _own.Load(_hasOwnLists ? stored : null);
        }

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
            Docked = new DockedConstruct(Block);
            Block.IsConnectedChanged += ForgetDocked;
            ConnectorSession.Instance?.Exchanging?.Ask(this);
            // The server does the moving: it hears the connector lock and items land in it.
            if (!MyAPIGateway.Session.IsServer || (Block.CubeGrid as MyCubeGrid)?.Projector != null)
                return;
            _isWatched = true;
            Block.IsConnectedChanged += LockChanged;
            _inventory = Block.GetInventory(0) as MyInventoryBase;
            if (_inventory != null)
                _inventory.ContentsChanged += ItemsChanged;
            // Items already in it, as the world loads, are moved on too.
            if (KeepsClear && _inventory != null && _inventory.GetItemsCount() > 0)
                ConnectorSession.Instance?.Jobs?.KeepClear(this);
            // Locked already as the world loads: no exchange, as it was made when it locked.
        }

        void LockChanged(IMyShipConnector connector) => ConnectorSession.Instance?.Jobs?.LockChanged(this);

        // Locked or unlocked, the construct is another, watched afresh on the next read.
        void ForgetDocked(IMyShipConnector connector) => Docked?.Forget();

        // The game raises no ContentsAdded for items a mod adds (seen in the game test, 2026-11-22), so any change wakes the job,
        // which finds nothing to do where items only left. Under Collect all the job rests and looks again, so turning it
        // off, which raises nothing, still clears.
        void ItemsChanged(MyInventoryBase inventory)
        {
            if (KeepsClear && inventory.GetItemsCount() > 0)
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
                Load(GameBinary.Unpack<StoredSetup>(saved));
            _hasReadStorage = true;
            ConnectorSession.Instance?.Groups?.Add(this);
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

            if (Docked != null)
            {
                Block.IsConnectedChanged -= ForgetDocked;
                Docked.Forget();
            }

            ConnectorSession.Instance?.ConnectorClosed(this);
            base.Close();
        }

        /// <inheritdoc />
        public override bool IsSerialized()
        {
            // Until the saved setup is read, the connector holds none, and writing it would wipe the blueprint's.
            if (_hasReadStorage)
            {
                var stored = ToStored();
                if (stored.Group == null && !stored.IsKeepClearOff && !stored.IsManual && stored.Offers == null && stored.Requests == null)
                    Block.Storage.Remove(StorageKey);
                else
                    Block.Storage[StorageKey] = GameBinary.Pack(stored);
            }

            return base.IsSerialized();
        }
    }
}
