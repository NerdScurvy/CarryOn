using System;
using System.IO;
using CarryOn.API.Common.Models;
using CarryOn.Common.Models;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using static CarryOn.Common.Models.CarryCodes;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Round-trips an entity through the engine's own save/load serialization so a row can
    /// assert on what actually survives a persistence boundary. This is the seam the
    /// orphan scenarios need: a live penalty removed from memory but not from the save is
    /// only observable after the entity is written and read back.
    /// <para>
    /// <see cref="SaveLoadInPlace"/> is the faithful path - it is exactly the method pair
    /// the engine uses to store an entity in the SaveGame and load it again
    /// (<c>Entity.ToBytes(forClient:false)</c> then <c>Entity.FromBytes(isSync:false)</c>,
    /// which flushes the stat dictionary into <c>WatchedAttributes["stats"]</c> and, on
    /// load, rebuilds it with <c>EntityStats.FromTreeAttributes</c>). The
    /// <c>WatchedAttributes</c> tree and the stats it mirrors is where a CarryOn penalty
    /// can outlive the carry.
    /// </para>
    /// </summary>
    internal static class EntityReload
    {
        /// <summary>
        /// Writes <paramref name="entity"/> through <c>Entity.ToBytes(forClient:false)</c>
        /// and reads it straight back through <c>Entity.FromBytes(isSync:false)</c> into the
        /// same instance. Same instance so the behavior byte-stream stays symmetric
        /// (behaviors are written from, and read into, the same <c>Properties.Server</c>
        /// set); a fresh clone would desync on the behavior segment. Returns the same
        /// entity for chaining.
        /// </summary>
        public static Entity SaveLoadInPlace(Entity entity)
        {
            ArgumentNullException.ThrowIfNull(entity);

            byte[] bytes;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                entity.ToBytes(writer, forClient: false);
                writer.Flush();
                bytes = stream.ToArray();
            }

            using var reader = new BinaryReader(new MemoryStream(bytes));
            entity.FromBytes(reader, isSync: false);
            return entity;
        }

        /// <summary>
        /// Reads a stat entry straight from the persisted watched tree
        /// (<c>WatchedAttributes["stats"][category][carryon:&lt;slot&gt;]</c>) rather than the
        /// live <c>EntityStats</c> dictionary, so a row can tell "dropped at save" apart
        /// from "present in the dictionary but not saved". Null when the entry is absent
        /// from the tree.
        /// </summary>
        public static float? TreeStat(Entity entity, string category, CarrySlot slot)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var statsTree = entity.WatchedAttributes.GetTreeAttribute("stats");
            var categoryTree = statsTree?.GetTreeAttribute(category);
            var slotCode = GetCarryCode(slot.ToString());
            if (categoryTree == null || !categoryTree.HasAttribute(slotCode)) return null;
            return categoryTree.GetFloat(slotCode);
        }

        /// <summary>The blended value of a category as the live engine reads it.</summary>
        public static float Blended(Entity entity, string category)
            => entity.Stats.GetBlended(category);

        /// <summary>The blended walk speed a player would move at right now.</summary>
        public static float WalkSpeed(Entity entity) => Blended(entity, Stats.WalkSpeed);
    }
}
