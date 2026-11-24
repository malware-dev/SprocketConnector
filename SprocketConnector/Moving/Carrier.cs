using System;
using System.Globalization;
using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI;
using VRage.Game.Entity;
using VRage.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>Where the world's save keeps what the mod remembers of the world: an entity of the mod's own, tied to no block.</summary>
    /// <remarks>
    ///     Made as Sprocket's carrier is. Only the server has one, and the game sends it to no client: a world variable would
    ///     reach every player that joins, and a block's storage travels with its blueprints. The game's backups of a world
    ///     keep it too. The game replicates only entity types it has a replicable for, and has none for a bare entity (its
    ///     sources, 2026-11-24), so a carrier loaded from a save, made a preview only after it is added, is not sent either.
    /// </remarks>
    public sealed class Carrier
    {
        /// <summary>Where the text sits in the entity's mod storage.</summary>
        /// <remarks>
        ///     Persisted, and claimed in <c>Content/Data/EntityComponents.sbc</c>, without which the game drops it at save:
        ///     another key reads as a world that remembers nothing.
        /// </remarks>
        public static readonly Guid Key = new Guid("4D58337E-A1E1-4E2E-8B23-E26F27FB3CCF");

        // Persisted: another name leaves every world's carrier unfound. Only the entity's id, which says nothing of anyone's ships.
        const string Variable = "sprocketconnector.carrier";

        readonly IMyEntity _entity;

        Carrier(IMyEntity entity)
        {
            _entity = entity;
            // Not saved by the game, so set on every carrier as it is made or found. The game sends a preview to no client.
            var plain = entity as MyEntity;
            if (plain != null)
                plain.IsPreview = true;
        }

        /// <summary>What the carrier holds, or empty.</summary>
        public string Text
        {
            get
            {
                string text;
                return _entity.Storage != null && _entity.Storage.TryGetValue(Key, out text) && text != null ? text : "";
            }
        }

        /// <summary>Whether the carrier has been removed from the world, as by a cleanup tool: the game saves it no more.</summary>
        public bool IsGone => _entity.MarkedForClose || _entity.Closed;

        /// <summary>Stores <paramref name="text" /> in the carrier.</summary>
        public void Write(string text)
        {
            _entity.Storage[Key] = text;
        }

        /// <summary>The world's carrier, or null for a world that has none yet.</summary>
        /// <remarks>A new world starts with the variables of the world the game ran before it, so the key is what is trusted.</remarks>
        public static Carrier Find()
        {
            var entity = Named();
            return entity != null && entity.Storage != null && entity.Storage.ContainsKey(Key) ? new Carrier(entity) : null;
        }

        // The entity the world's variable names, or null.
        static IMyEntity Named()
        {
            string said;
            long id;
            IMyEntity entity;
            return MyAPIGateway.Utilities.GetVariable(Variable, out said)
                   && long.TryParse(said, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                   && MyAPIGateway.Entities.TryGetEntityById(id, out entity)
                ? entity
                : null;
        }

        /// <summary>Makes the world's carrier, holding nothing yet.</summary>
        /// <remarks>
        ///     The carrier the variable names is taken again where its key was lost, as when the mod was removed for a save, which
        ///     drops a key no mod claims: otherwise each such world would gather carriers. Only a bare entity holding nothing,
        ///     as the carrier is then, never another mod's or one holding anything.
        /// </remarks>
        public static Carrier Make()
        {
            var named = Named();
            // A carrier always has storage, so a bare entity without, as another mod's, is never taken.
            if (named != null && named.GetType() == typeof(MyEntity) && !named.MarkedForClose && named.Storage != null && named.Storage.Count == 0)
            {
                named.Save = true;
                named.Storage[Key] = "";
                return new Carrier(named);
            }

            var entity = new MyEntity();
            entity.Init(null, null, null, null);
            entity.Save = true;
            // A preview before it is added, so the game never takes it for one to send.
            entity.IsPreview = true;
            entity.Storage = new MyModStorageComponent();
            entity.Storage[Key] = "";
            MyAPIGateway.Entities.AddEntity(entity);
            // As text, the one kind of variable the save takes without question. Set during a save, it still lands in it: the
            // game writes the live variables out once the save has been built.
            MyAPIGateway.Utilities.SetVariable(Variable, entity.EntityId.ToString(CultureInfo.InvariantCulture));
            return new Carrier(entity);
        }
    }
}
