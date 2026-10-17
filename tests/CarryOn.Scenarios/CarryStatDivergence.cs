using System;
using CarryOn.API.Common.Models;
using CarryOn.Common.Models;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using static CarryOn.Common.Models.CarryCodes;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Constructs the persisted-state divergences the orphan rows exercise: the
    /// <c>carryon:Carried</c> watched subtree and its sibling <c>stats/carryon:&lt;slot&gt;</c>
    /// entry drifting apart, exactly as a skipped remove funnel leaves them. Every edit
    /// uses the <see cref="CarryCodes"/> keys rather than literals, so a production
    /// rename moves the helper with it, and every row constructs the same shapes rather
    /// than hand-rolling tree edits.
    /// </summary>
    internal static class CarryStatDivergence
    {
        /// <summary>The raw value of one category/slot stat entry, or null when absent.</summary>
        public static float? Stat(Entity entity, string category, CarrySlot slot)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var slotCode = GetCarryCode(slot.ToString());
            foreach (var categoryEntry in entity.Stats)
            {
                if (!string.Equals(categoryEntry.Key, category, StringComparison.Ordinal)) continue;
                foreach (var value in categoryEntry.Value.ValuesByKey)
                {
                    if (string.Equals(value.Key, slotCode, StringComparison.Ordinal))
                        return value.Value.Value;
                }
            }

            return null;
        }

        public static float? Walk(Entity entity, CarrySlot slot) => Stat(entity, Stats.WalkSpeed, slot);

        public static float? Hunger(Entity entity, CarrySlot slot) => Stat(entity, Stats.HungerRate, slot);

        /// <summary>True when the carried tree still holds the slot's subtree.</summary>
        public static bool HasCarrySlot(Entity entity, CarrySlot slot)
        {
            ArgumentNullException.ThrowIfNull(entity);
            return entity.WatchedAttributes.GetTreeAttribute(AttributeKeys.Watched.EntityCarried)
                ?.HasAttribute(slot.ToString()) == true;
        }

        /// <summary>
        /// Removes the slot's <c>carryon:Carried</c> subtree directly, bypassing
        /// <c>CarryStateService.RemoveCarried</c> / <c>StopSlotAnimationAndStats</c>, so the
        /// sibling stat entry is left behind. Models any carried-tree clear that does not go
        /// through the remove funnels: an interrupted remove, a future non-funnel clear, a
        /// migration that drops the subtree.
        /// </summary>
        public static void StripCarrySlotBypassingFunnel(Entity entity, CarrySlot slot)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var root = entity.WatchedAttributes.GetTreeAttribute(AttributeKeys.Watched.EntityCarried);
            root?.RemoveAttribute(slot.ToString());
            entity.WatchedAttributes.MarkPathDirty(AttributeKeys.Watched.EntityCarried);
        }

        /// <summary>
        /// Writes a bare <c>stats/&lt;category&gt;/carryon:&lt;slot&gt;</c> entry with no backing
        /// carried tree. The pure-orphan shape: a stat that survives with nothing carried.
        /// </summary>
        public static void InjectStatWithoutCarry(Entity entity, CarrySlot slot, string category, float value)
        {
            ArgumentNullException.ThrowIfNull(entity);
            entity.Stats.Set(category, GetCarryCode(slot.ToString()), value, persistent: false);
        }

        /// <summary>
        /// Writes a bare stat entry directly into the persisted watched tree without touching
        /// the live <c>EntityStats</c> dictionary, so a row can model a save that carries an
        /// entry the running dictionary does not know about (what a raw-tree edit or an
        /// older save can produce).
        /// </summary>
        public static void InjectPersistedTreeStat(Entity entity, CarrySlot slot, string category, float value)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var stats = entity.WatchedAttributes.GetTreeAttribute("stats")
                ?? (ITreeAttribute)(entity.WatchedAttributes["stats"] = new TreeAttribute());
            var categoryTree = stats.GetTreeAttribute(category)
                ?? (ITreeAttribute)(stats[category] = new TreeAttribute());
            categoryTree.SetFloat(GetCarryCode(slot.ToString()), value);
            entity.WatchedAttributes.MarkPathDirty("stats");
        }

        /// <summary>Removes a stat entry from the entity stats (dictionary and watched tree).</summary>
        public static void StripStatBypassingFunnel(Entity entity, CarrySlot slot, string category)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var slotCode = GetCarryCode(slot.ToString());
            entity.Stats.Remove(category, slotCode);
        }

        /// <summary>Injects a bare carried tree slot tree that is present but unreadable (missing-block shape).</summary>
        public static ITreeAttribute InjectUnreadableCarrySlot(Entity entity, CarrySlot slot, IWorldAccessor world)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var root = entity.WatchedAttributes.GetTreeAttribute(AttributeKeys.Watched.EntityCarried)
                ?? (ITreeAttribute)(entity.WatchedAttributes[AttributeKeys.Watched.EntityCarried] = new TreeAttribute());
            var slotTree = new TreeAttribute();
            var stack = new ItemStack { Class = EnumItemClass.Block, Id = 999999 };
            slotTree.SetItemstack(AttributeKeys.CarriedBlockData.Stack, stack);
            root[slot.ToString()] = slotTree;
            entity.WatchedAttributes.MarkPathDirty(AttributeKeys.Watched.EntityCarried);
            return slotTree;
        }
    }
}
