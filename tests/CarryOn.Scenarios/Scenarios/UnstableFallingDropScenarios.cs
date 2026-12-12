using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Atlas.XUnit;
using CarryOn.API.Common.Models;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Class U - dropped carried blocks on unstable support. The vanilla game
    /// gives fired storage vessels, flowerpots, planters and loot vessels an
    /// unstable-falling block behavior: set on support it considers
    /// insufficient, the block slides or falls, potentially far. The premise
    /// rows (U1/U2) pin that behavior discriminator and the vessel acquire
    /// helper. The flat-water replication rows (U3-U5) drop such blocks over
    /// a still-water pool from a quick drop and from a damage drop, assert
    /// the placement lands them in the top water layer (liquid counts as
    /// support to the search), and trace what the vanilla block simulation
    /// does with the placed blocks afterwards. Chests never carry the
    /// behavior, so the chest rows of GravityDropScenarios remain the
    /// control for every row here.
    /// </summary>
    [Trait("area", "Drop")]
    [Trait("summary", "Dropped carried blocks on unstable support: premise rows pin which default-carryable blocks carry the vanilla unstable-falling behavior, and replication rows drop vessels and flowerpots over water from quick and damage drops, tracing what the vanilla block simulation does with the placed blocks.")]
    public class UnstableFallingDropScenarios : DropModeScenarioBase
    {
        private const string PlanterFirstPart = "clayplanter";
        private const string PlanterExactCode = "game:clayplanter-blue-fired";
        private const string LootVesselFirstPart = "lootvessel";

        // Fresh class world: the pool coordinates may mirror GravityDrop's.
        private const int PoolX = 18;
        private const int PoolZ = 14;
        private const int PoolDepth = 3;

        // Aftermath observation: tick in windows and trace after each one,
        // so the vanilla block simulation's reaction is visible in the row's
        // failure output while the end-state assert is being pinned.
        private const int AftermathWindows = 8;
        private const int TicksPerWindow = 25;

        /// <summary>
        /// U1 - the behavior discriminator any placement-stability gate would
        /// gate on: the fired storage vessel, flowerpot and planter fixtures
        /// carry the vanilla unstable-falling block behavior, the chest
        /// fixture does not, and the default-carryable loot vessel carries it
        /// too - the unstable family is wider than the fired-container set.
        /// </summary>
        [Trait("summary", "The fired storage vessel, flowerpot, planter and default-carryable loot vessel fixtures all carry the vanilla unstable-falling block behavior, and the chest fixture does not.")]
        [Trait("pins", "The fixture blocks differ in exactly the behavior a placement-stability gate would gate on, and the default-carryable unstable family includes the loot vessel.")]
        [Trait("role", "premise")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselFlowerpotPlanterCarryUnstableFalling_ChestDoesNot()
        {
            var vessel = FindBlockByFirstCodePart(VesselFirstPart, VesselExactCode);
            var flowerpot = FindBlockByFirstCodePart(FlowerpotFirstPart);
            var planter = FindBlockByFirstCodePart(PlanterFirstPart, PlanterExactCode);
            var lootVessel = FindBlockByFirstCodePart(LootVesselFirstPart);
            var chest = FindBlockByFirstCodePart("chest", ChestCode);

            Assert.True(vessel != null, $"No {VesselFirstPart} block found in the block registry");
            Assert.True(flowerpot != null, $"No {FlowerpotFirstPart} block found in the block registry");
            Assert.True(planter != null, $"No {PlanterFirstPart} block found in the block registry");
            Assert.True(lootVessel != null, $"No {LootVesselFirstPart} block found in the block registry");
            Assert.True(chest != null, "No chest block found in the block registry");

            Assert.True(CarriesUnstableFalling(vessel!),
                $"The fired storage vessel fixture must carry the vanilla unstable-falling behavior");
            Assert.True(CarriesUnstableFalling(flowerpot!),
                "The flowerpot fixture must carry the vanilla unstable-falling behavior");
            Assert.True(CarriesUnstableFalling(planter!),
                "The planter fixture must carry the vanilla unstable-falling behavior");
            Assert.False(CarriesUnstableFalling(chest!),
                "The chest fixture must not carry the vanilla unstable-falling behavior");
            Assert.True(CarriesUnstableFalling(lootVessel!),
                "The loot vessel carries the vanilla unstable-falling behavior - the default-carryable unstable family includes it");

            await World.Ticks(1);
        }

        /// <summary>
        /// U2 - the vessel acquire helper under the shipped default config:
        /// a fired storage vessel placed as a fixture picks up into the hands
        /// carry and leaves the fixture cell air - the input every
        /// unstable-support drop row needs.
        /// </summary>
        [Trait("summary", "With vessel carrying at its default-on setting, a fired storage vessel fixture picks up into the hands carry and consumes the fixture cell.")]
        [Trait("pins", "The vessel acquire helper works end-to-end under the shipped default config.")]
        [Trait("role", "premise")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselPickupIntoHands_DefaultConfig()
        {
            Assert.True(Mod.Config.Carryables.StorageVessel,
                "Seed must keep storage-vessel carrying enabled");

            BlockPos fixture = Pt(21, 1, 21);
            var player = await JoinPlayer("VesselPicker");
            await AcquireVesselAsync(player, fixture);

            Assert.True(Carry.IsCarrySlotOccupied(player.Entity, CarrySlot.Hands),
                "The picked-up vessel must occupy the hands carry slot");
        }

        // ---- U3-U5: flat-water replication rows ----

        /// <summary>
        /// U3 - the vessel twin of the chest over-water row: the default drop
        /// mode places the vessel into the pool's top water layer (the
        /// search treats liquid as support), and the vanilla block simulation
        /// then reacts to the freshly-placed unsupported vessel. The
        /// aftermath assert pins the observed end state.
        /// </summary>
        [Trait("summary", "A default-mode vessel drop over a still-water pool places the vessel into the top water layer, and the vanilla block simulation then sinks it to the pool floor.")]
        [Trait("pins", "Liquid counts as support for a placement drop even for a block vanilla will not keep there, and the placed vessel sinks to the pool floor.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior: the placement half is expected to flip red-first when an unstable-support placement gate lands.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropOverTwoWaterLayers_PlacesInTopLayer_ThenSinksToPoolFloor()
        {
            AssertPremise();

            BlockPos basinMin = Pt(PoolX, 0, PoolZ);
            await BuildWaterPool(basinMin, PoolDepth);
            int poolTopY = basinMin.Y + PoolDepth - 1;
            BlockPos surfaceCenter = new(basinMin.X, poolTopY, basinMin.Z);
            var player = await JoinPlayer("VesselDropper");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            await player.TeleportTo(Pt(PoolX, 6, PoolZ));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The default drop mode must place the vessel before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(surfaceCenter, 2, 2, VesselFirstPart);
            Assert.Single(placed);
            Assert.True(placed[0].Y == poolTopY,
                $"Vessel must replace the top water layer at y={poolTopY}, found y={placed[0].Y}");
            AssertInsideBasin(placed[0], basinMin);

            var trace = await SettleAndTraceAsync(surfaceCenter, VesselFirstPart);
            var settled = CellsAroundWithFirstPart(surfaceCenter, 6, 4, VesselFirstPart);
            Assert.True(settled.Count == 1 && settled[0].Y == basinMin.Y,
                $"Aftermath: expected the placed vessel to sink to the pool floor (y={basinMin.Y}). "
                + $"End state: {DescribeDropoutAround(surfaceCenter, VesselFirstPart)}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        /// <summary>
        /// U4 - the flowerpot over-water row: a second default-carryable
        /// unstable-family member through the same geometry, proving the
        /// exposure is the behavior class rather than a vessel-specific
        /// quirk. Same placement pin, same aftermath observation.
        /// </summary>
        [Trait("summary", "A default-mode flowerpot drop over a still-water pool places the pot into the top water layer, and the vanilla block simulation then sinks it to the pool floor.")]
        [Trait("pins", "The over-water placement exposure holds for the unstable-falling family, not just vessels, and the placed flowerpot sinks to the pool floor.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior: the placement half is expected to flip red-first when an unstable-support placement gate lands.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task FlowerpotDropOverWater_PlacesInTopLayer_ThenSinksToPoolFloor()
        {
            AssertPremise();

            BlockPos basinMin = Pt(PoolX, 0, PoolZ);
            await BuildWaterPool(basinMin, PoolDepth);
            int poolTopY = basinMin.Y + PoolDepth - 1;
            BlockPos surfaceCenter = new(basinMin.X, poolTopY, basinMin.Z);
            var player = await JoinPlayer("PotDropper");
            await AcquireFlowerpotAsync(player, Pt(24, 1, 18));

            await player.TeleportTo(Pt(PoolX, 6, PoolZ));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The default drop mode must place the flowerpot before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(surfaceCenter, 2, 2, FlowerpotFirstPart);
            Assert.Single(placed);
            Assert.True(placed[0].Y == poolTopY,
                $"Flowerpot must replace the top water layer at y={poolTopY}, found y={placed[0].Y}");
            AssertInsideBasin(placed[0], basinMin);

            var trace = await SettleAndTraceAsync(surfaceCenter, FlowerpotFirstPart);
            var settled = CellsAroundWithFirstPart(surfaceCenter, 6, 4, FlowerpotFirstPart);
            Assert.True(settled.Count == 1 && settled[0].Y == basinMin.Y,
                $"Aftermath: expected the placed flowerpot to sink to the pool floor (y={basinMin.Y}). "
                + $"End state: {DescribeDropoutAround(surfaceCenter, FlowerpotFirstPart)}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        /// <summary>
        /// U5 - the alive-player damage vector: a sub-lethal hit above the
        /// hands threshold while standing over the pool drops the carried
        /// vessel through the same placement search as a quick-drop. The
        /// death path already lands carried blocks as entities (vanilla
        /// refuses a dead player's world write); this row pins the exposure
        /// that remains - damage and quick drops from a living player.
        /// </summary>
        [Trait("summary", "A 5-point hit above the hands threshold, taken while standing over a still-water pool, drops the carried vessel into the pool's top water layer.")]
        [Trait("pins", "The damage drop runs the same placement search as a quick-drop, placing the vessel onto liquid support from a living player.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior: the placement is expected to flip red-first when an unstable-support placement gate lands.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task DamageDropOverWater_PlacesVesselInTopLayer()
        {
            AssertPremise();

            BlockPos basinMin = Pt(PoolX, 0, PoolZ);
            await BuildWaterPool(basinMin, PoolDepth);
            int poolTopY = basinMin.Y + PoolDepth - 1;
            BlockPos surfaceCenter = new(basinMin.X, poolTopY, basinMin.Z);
            var player = await JoinPlayer("DamageDropper");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            await player.TeleportTo(Pt(PoolX, 6, PoolZ));
            using (SubscribeBlockDropped())
            {
                player.Entity.ReceiveDamage(
                    new DamageSource { Type = EnumDamageType.BluntAttack, SourcePos = player.Entity.Pos.XYZ },
                    5f);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The damage drop must place the vessel before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(surfaceCenter, 2, 2, VesselFirstPart);
            Assert.Single(placed);
            Assert.True(placed[0].Y == poolTopY,
                $"Vessel must land in the top water layer at y={poolTopY}, found y={placed[0].Y}");
            AssertInsideBasin(placed[0], basinMin);
        }

        // ---- Pool geometry and aftermath observation ----

        /// <summary>Lists cells within the box whose block code's first part matches.</summary>
        private List<BlockPos> CellsAroundWithFirstPart(BlockPos center, int radius, int yRadius, string firstCodePart)
        {
            var found = new List<BlockPos>();
            var accessor = World.Api.World.BlockAccessor;
            for (int dx = -radius; dx <= radius; dx++)
            for (int dy = -yRadius; dy <= yRadius; dy++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                var pos = new BlockPos(center.X + dx, center.Y + dy, center.Z + dz);
                if (accessor.GetBlock(pos).Code?.FirstCodePart() == firstCodePart) found.Add(pos);
            }
            return found;
        }

        private static string FormatCells(List<BlockPos> cells)
        {
            if (cells.Count == 0) return "none";
            var parts = new List<string>(cells.Count);
            foreach (var cell in cells) parts.Add($"{cell.X},{cell.Y},{cell.Z}");
            return string.Join(" | ", parts);
        }

        /// <summary>
        /// One line of the aftermath trace: where the dropped block's family
        /// sits, how many item entities are near, and any other entities in
        /// the area - a vanilla falling-block entity would surface here.
        /// </summary>
        private string DescribeDropoutAround(BlockPos center, string firstCodePart)
        {
            var cells = CellsAroundWithFirstPart(center, 6, 4, firstCodePart);
            var others = new List<string>();
            foreach (var e in World.Api.World.LoadedEntities.Values)
            {
                var code = e.Code?.ToString() ?? "";
                if (code.Length == 0) continue;
                if (code == CarriedBlockEntityCode || code == ItemEntityCode || code == "game:player") continue;
                var p = e.Pos.AsBlockPos;
                if (Math.Abs(p.X - center.X) <= 6 && Math.Abs(p.Y - center.Y) <= 6 && Math.Abs(p.Z - center.Z) <= 6)
                    others.Add($"{code}@{p.X},{p.Y},{p.Z}");
            }
            return $"blocks[{FormatCells(cells)}] items={CountItemEntitiesAround(center, 6)} others[{string.Join(" | ", others)}]";
        }

        /// <summary>Ticks the world in windows, tracing the aftermath after each window.</summary>
        private async Task<List<string>> SettleAndTraceAsync(BlockPos center, string firstCodePart)
        {
            var trace = new List<string>();
            for (int window = 0; window < AftermathWindows; window++)
            {
                await World.Ticks(TicksPerWindow);
                trace.Add($"{(window + 1) * TicksPerWindow}t: {DescribeDropoutAround(center, firstCodePart)}");
            }
            return trace;
        }

        private void AssertInsideBasin(BlockPos p, BlockPos basinMin)
        {
            Assert.True(p.X >= basinMin.X && p.X <= basinMin.X + 1 && p.Z >= basinMin.Z && p.Z <= basinMin.Z + 1,
                $"Expected a pool-footprint cell, found {p}");
        }

        // ---- Behavior scan ----

        /// <summary>
        /// True when the block carries the vanilla unstable-falling
        /// behavior. Matched by behavior type name rather than a compile-time
        /// content reference: the behavior ships in the game's bundled
        /// content assembly, and a name match also catches modded blocks
        /// that mount the same behavior.
        /// </summary>
        private static bool CarriesUnstableFalling(Block block)
        {
            foreach (var behavior in block.BlockBehaviors)
            {
                if (behavior == null) continue;
                if (behavior.GetType().Name.Contains("UnstableFalling", StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }
}
