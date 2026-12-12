using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Atlas.XUnit;
using CarryOn.API.Common.Models;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Class U - dropped carried blocks on unstable support. The vanilla game
    /// gives fired storage vessels, flowerpots, planters and loot vessels an
    /// unstable-falling block behavior: set on support it considers
    /// insufficient, the block slides or falls, potentially far. The premise
    /// rows (U1/U2/U7) pin the behavior discriminator, the vessel acquire
    /// helper, and the falling-blocks world gate. The replication rows drop
    /// such blocks over flat and wedge-floored water and onto slabs - from
    /// quick and damage drops - assert where the placement search lands them,
    /// and trace what the vanilla block simulation does with the placed
    /// blocks afterwards. Chests never carry the behavior, so the chest rows
    /// of GravityDropScenarios and the slab control here remain the controls
    /// for every vessel row.
    /// </summary>
    [Trait("area", "Drop")]
    [Trait("summary", "Dropped carried blocks on unstable support: premise rows pin which default-carryable blocks carry the vanilla unstable-falling behavior, and replication rows drop vessels and flowerpots over flat and wedge-floored water and onto slabs from quick and damage drops, tracing what the vanilla block simulation does with the placed blocks.")]
    public class UnstableFallingDropScenarios : DropModeScenarioBase
    {
        private const string PlanterFirstPart = "clayplanter";
        private const string PlanterExactCode = "game:clayplanter-blue-fired";
        private const string LootVesselFirstPart = "lootvessel";

        // Fresh class world: the pool coordinates may mirror GravityDrop's.
        private const int PoolX = 18;
        private const int PoolZ = 14;
        private const int PoolDepth = 3;

        // The partial-height slab fixture (the GravityDrop G11 slab).
        private const string SlabCode = "game:stonepathslab-free";

        // Wedge pool: 2 wide (x), 4 long (z); the rock floor steps down one
        // block per z from the shallow end to the deep end at basinMin.Z,
        // still water above every step up to a flat surface. The deep end is
        // 4 water cells deep, the shallow end 1.
        private const int WedgeX = 18;
        private const int WedgeZ = 14;
        private const int WedgeLength = 4;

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

        /// <summary>
        /// U6 - the wedge row: a submerged drop over a stepped pool floor.
        /// The placement search lands the vessel on the deepest in-range
        /// step-floor cell, and the aftermath observes whether the vanilla
        /// block simulation slides it downhill. A full-solid step floor is
        /// the support class the reported seabed slide would have to start
        /// from if solid landings cascaded - this row pins which way that
        /// answers.
        /// </summary>
        [Trait("summary", "A submerged vessel drop over a wedge-floored pool places the vessel onto a step-floor cell, and the vessel stays on that full-solid support rather than sliding down the wedge.")]
        [Trait("pins", "A placement resting on full-solid rock under still water is stable: the vanilla block simulation does not slide it downhill, so the reported seabed slide must begin from partial or liquid support, not from solid-floor landings.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior: the placement half is expected to flip red-first when an unstable-support placement gate lands.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropSubmerged_PlacesOnWedgeStepFloor_ThenStays()
        {
            AssertPremise();

            BlockPos basinMin = Pt(WedgeX, 0, WedgeZ);
            await BuildWedgePoolAsync(basinMin);
            int waterTop = basinMin.Y + WedgeLength;
            // The deepest in-range floor-adjacent cell below the middle-step
            // drop spot: the z=15 step's floor top is basinMin.Y+1, so its
            // lowest water cell is one higher.
            BlockPos placedCell = new(basinMin.X, basinMin.Y + 2, basinMin.Z + 1);
            BlockPos dropSpot = new(basinMin.X, waterTop, basinMin.Z + 2);
            var player = await JoinPlayer("WedgeDropper");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            await player.TeleportTo(dropSpot);
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The default drop mode must place the vessel before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(placedCell, 6, 5, VesselFirstPart);
            Assert.Single(placed);
            Assert.True(IsSameCell(placed[0], placedCell),
                $"Vessel must land on the wedge step floor-adjacent cell {placedCell}, found {FormatCells(placed)}. "
                + $"Basin state: {DescribeDropoutAround(placedCell, VesselFirstPart)}");

            var trace = await SettleAndTraceAsync(placedCell, VesselFirstPart);
            var settled = CellsAroundWithFirstPart(placedCell, 6, 5, VesselFirstPart);
            Assert.True(settled.Count == 1 && IsSameCell(settled[0], placedCell),
                $"Aftermath: expected the vessel to stay on the wedge step cell {placedCell} "
                + "- full-solid support under water is what a stable placement looks like. "
                + $"End state: {DescribeDropoutAround(placedCell, VesselFirstPart)}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        /// <summary>
        /// U7 - the world gate the unstable-falling aftermath depends on: the
        /// test world must not disable falling blocks, or every aftermath row
        /// above would pin a disabled simulation. The step-2 sinks already
        /// prove the simulation reacts; this row pins the reported setting so
        /// the dependency is explicit.
        /// </summary>
        [Trait("summary", "The Atlas default world does not disable falling blocks, so the unstable-falling aftermath rows exercise the live simulation.")]
        [Trait("pins", "The aftermath rows run with the falling-block simulation enabled, not silently against a disabled gate.")]
        [Trait("role", "premise")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task WorldAllowsFallingBlocks_Premise()
        {
            // The setting lives in the world configuration (an absent key
            // means the engine default, which enables falling blocks).
            var worldConfig = World.Api.World.Config;
            var value = worldConfig.GetString("allowFallingBlocks");
            Assert.True(value == null || value != "false",
                $"The test world must not disable falling blocks, found allowFallingBlocks='{value}'");
            await Task.CompletedTask;
        }

        // ---- U8-U10: slab rows ----

        /// <summary>
        /// U8 - the flat-slab row: the first block-placement-on-slab pin of
        /// any kind (the standing rows of GravityDrop pin only entity
        /// landings on partial surfaces). A vessel dropped from a hover over
        /// a ground-level slab lands on the slab-top cell - partial-height
        /// blocks pass the support check - and the observed aftermath is
        /// that the vessel STAYS: a full-footprint partial-height slab is
        /// sufficient support for the vanilla unstable-falling behavior.
        /// </summary>
        [Trait("summary", "A vessel drop hovering over a slab on flat ground places the vessel onto the slab-top cell, and the vanilla block simulation leaves it there.")]
        [Trait("pins", "A full-footprint partial-height slab counts as support to the placement search AND to the vanilla unstable-falling behavior - a vessel resting on one is stable.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior: the placement half is expected to flip red-first when an unstable-support placement gate lands; the stability half is a vanilla answer the gate must preserve for slabs.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropOnSlab_PlacesOnSlab_AndStays()
        {
            AssertPremise();

            BlockPos slabCell = Pt(-10, 1, -10);
            World.SetBlock(SlabCode, slabCell);
            Assert.Equal(SlabCode, World.BlockAt(slabCell).Code?.ToString());
            AssertSolidBelow(slabCell);
            BlockPos slabTopCell = slabCell.UpCopy();
            var player = await JoinPlayer("SlabVesselDrop");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            // Hover: the terrain cells around the slab fall out of the search
            // range, so the slab-top cell is the deepest in-range candidate.
            await player.TeleportTo(Pt(-10, 5, -10));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The default drop mode must place the vessel before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(slabTopCell, 4, 3, VesselFirstPart);
            Assert.Single(placed);
            Assert.True(IsSameCell(placed[0], slabTopCell),
                $"Vessel must land on the slab-top cell {slabTopCell}, found {FormatCells(placed)}. "
                + $"State: {DescribeDropoutAround(slabTopCell, VesselFirstPart)}");

            var trace = await SettleAndTraceAsync(slabTopCell, VesselFirstPart);
            var settled = CellsAroundWithFirstPart(slabTopCell, 6, 5, VesselFirstPart);
            Assert.True(settled.Count == 1 && IsSameCell(settled[0], slabTopCell),
                "Aftermath: a full-footprint partial-height slab is sufficient vanilla support, "
                + $"so the vessel must stay on the slab-top cell {slabTopCell}. "
                + $"End state: {DescribeDropoutAround(slabTopCell, VesselFirstPart)}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        /// <summary>
        /// U9 - the ledge slab row: a slab on the deep-end wall top of the
        /// wedge pool - partial support one cell above the water surface,
        /// deep water one cell beyond it. The vessel lands on the slab-top
        /// cell, and the observed aftermath is that it STAYS: the
        /// stonepathslab support class is sufficient even perched above deep
        /// water, so the reported slide is not reproduced by this shape.
        /// The straw-bedding rows below chase the reported support class.
        /// </summary>
        [Trait("summary", "A vessel dropped onto a slab at the deep water's edge lands on the slab-top cell and stays there - the stonepathslab support class is sufficient even one cell above deep water.")]
        [Trait("pins", "Partial-height full-footprint support does not topple a placed vessel, even perched above deep water; the reported hay-bed slide is a different support class, not any partial block.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior: the placement half is expected to flip red-first when an unstable-support placement gate lands; the stability half is a vanilla answer the gate must preserve for slabs.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropOnSlabAtLedge_PlacesOnSlab_AndStays()
        {
            AssertPremise();

            BlockPos basinMin = Pt(WedgeX, 0, WedgeZ);
            await BuildWedgePoolAsync(basinMin);
            int waterTop = basinMin.Y + WedgeLength;

            // The ledge slab on the deep-end wall top: partial support one
            // cell above the water surface, the deep water one cell beyond.
            BlockPos slabCell = new(basinMin.X, waterTop + 1, basinMin.Z - 1);
            World.SetBlock(SlabCode, slabCell);
            Assert.Equal(SlabCode, World.BlockAt(slabCell).Code?.ToString());
            AssertSolidBelow(slabCell);
            BlockPos slabTopCell = slabCell.UpCopy();
            BlockPos deepFloorCell = new(basinMin.X, basinMin.Y + 1, basinMin.Z);

            var player = await JoinPlayer("LedgeVesselDrop");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            // Hover over the slab: the water cells sort no deeper than the
            // slab-top at this height, and one cell of player settle is
            // tolerated.
            await player.TeleportTo(Pt(WedgeX, 9, WedgeZ - 1));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The default drop mode must place the vessel before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(slabTopCell, 6, 5, VesselFirstPart);
            Assert.Single(placed);
            Assert.True(IsSameCell(placed[0], slabTopCell),
                $"Vessel must land on the ledge slab-top cell {slabTopCell}, found {FormatCells(placed)}. "
                + $"State: {DescribeDropoutAround(slabTopCell, VesselFirstPart)}");

            var trace = await SettleAndTraceAsync(slabTopCell, VesselFirstPart);
            var settled = CellsAroundWithFirstPart(deepFloorCell, 8, 7, VesselFirstPart);
            Assert.True(settled.Count == 1 && IsSameCell(settled[0], slabTopCell),
                $"Aftermath: the stonepathslab support class is sufficient even above deep water, "
                + $"so the vessel must stay on the ledge slab-top cell {slabTopCell}. "
                + $"End state: {DescribeDropoutAround(deepFloorCell, VesselFirstPart)}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        /// <summary>
        /// U10 - the chest control: a block with no unstable-falling
        /// behavior lands on the same slab geometry and STAYS there. The
        /// blast-radius pin for the eventual placement gate: whatever it
        /// changes for vessels, chest placement on slabs must keep working.
        /// </summary>
        [Trait("summary", "A chest dropped onto the same slab geometry lands on the slab-top cell and stays there through the settle window.")]
        [Trait("pins", "Partial-height support is legitimate for blocks without the unstable-falling behavior: the placement search's slab handling must keep serving them.")]
        [Trait("role", "control")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task ChestDropOnSlab_PlacesOnSlab_AndStays()
        {
            AssertPremise();

            BlockPos slabCell = Pt(-10, 1, -10);
            World.SetBlock(SlabCode, slabCell);
            Assert.Equal(SlabCode, World.BlockAt(slabCell).Code?.ToString());
            AssertSolidBelow(slabCell);
            BlockPos slabTopCell = slabCell.UpCopy();
            var player = await JoinPlayer("SlabChestDrop");
            await AcquireChestAsync(player, Pt(24, 1, 18));

            await player.TeleportTo(Pt(-10, 5, -10));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The default drop mode must place the chest before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = ChestCellsAround(slabTopCell, 2, 1);
            Assert.Single(placed);
            Assert.True(IsSameCell(placed[0], slabTopCell),
                $"Chest must land on the slab-top cell {slabTopCell}, found {FormatCells(placed)}");

            var trace = await SettleAndTraceAsync(slabTopCell, "chest");
            var settled = ChestCellsAround(slabTopCell, 6, 5);
            Assert.True(settled.Count == 1 && IsSameCell(settled[0], slabTopCell),
                $"Aftermath: the chest has no unstable-falling behavior and must stay on the slab-top cell {slabTopCell}. "
                + $"End state: {DescribeDropoutAround(slabTopCell, "chest")}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        /// <summary>
        /// U11 - the straw-bedding row: the reported "hay bed" support
        /// class. Straw bedding is a low, small-footprint pile - a different
        /// partial-support class than the full-footprint slab. The vessel
        /// lands on the cell above the bedding, and the observed aftermath
        /// is that it STAYS: no static partial-support class reproduces the
        /// reported slide under vanilla 1.22.7.
        /// </summary>
        [Trait("summary", "A vessel drop hovering over straw bedding on flat ground places the vessel onto the cell above the bedding, and the vanilla block simulation leaves it there.")]
        [Trait("pins", "The straw-bedding support class - the reported hay bed - is sufficient vanilla support for a placed vessel; no static partial-support class topples it.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior: the placement half is expected to flip red-first when an unstable-support placement gate lands; the stability half is a vanilla answer any gate must preserve for this support class.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropOnStrawBedding_PlacesOnBedding_AndStays()
        {
            AssertPremise();

            BlockPos beddingCell = Pt(-10, 1, -10);
            PlaceFirstPartBlock("strawbedding", beddingCell);
            BlockPos beddingTopCell = beddingCell.UpCopy();
            var player = await JoinPlayer("BedVesselDrop");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            await player.TeleportTo(Pt(-10, 5, -10));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The default drop mode must place the vessel before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(beddingTopCell, 4, 3, VesselFirstPart);
            Assert.Single(placed);
            Assert.True(IsSameCell(placed[0], beddingTopCell),
                $"Vessel must land on the cell above the bedding {beddingTopCell}, found {FormatCells(placed)}. "
                + $"State: {DescribeDropoutAround(beddingTopCell, VesselFirstPart)}");

            var trace = await SettleAndTraceAsync(beddingTopCell, VesselFirstPart);
            var settled = CellsAroundWithFirstPart(beddingTopCell, 6, 5, VesselFirstPart);
            Assert.True(settled.Count == 1 && IsSameCell(settled[0], beddingTopCell),
                "Aftermath: the straw-bedding support class is sufficient vanilla support, "
                + $"so the vessel must stay on the cell above the bedding {beddingTopCell}. "
                + $"End state: {DescribeDropoutAround(beddingTopCell, VesselFirstPart)}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        /// <summary>
        /// U12 - the reported shape itself: straw bedding on the deep-end
        /// wall top of the wedge pool - the hay-bed-at-the-water's-edge
        /// corner. The vessel lands on the cell above the bedding, and the
        /// observed aftermath is that it STAYS: the reported slide does not
        /// reproduce under static vanilla conditions, from this or any
        /// other partial-support class tested. The reproducible loss vector
        /// is the liquid-target sink (U3/U4); the reported seabed slide is
        /// attributable to the reporter's modded water dynamics or the
        /// 1.14 placement geometry.
        /// </summary>
        [Trait("summary", "A vessel dropped onto straw bedding at the deep water's edge lands on the cell above the bedding and stays there - the reported hay-bed slide does not reproduce under static vanilla conditions.")]
        [Trait("pins", "The reported slide is not reproducible from a static partial-support placement in vanilla 1.22.7; the reproducible loss vector is the liquid-target sink, and a fix gate must preserve vanilla's own acceptance of partial static support.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior: the placement half is expected to flip red-first when an unstable-support placement gate lands; the stability half records a vanilla answer, which narrows the fix to the liquid-target case.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropOnBeddingAtLedge_PlacesOnBedding_AndStays()
        {
            AssertPremise();

            BlockPos basinMin = Pt(WedgeX, 0, WedgeZ);
            await BuildWedgePoolAsync(basinMin);
            int waterTop = basinMin.Y + WedgeLength;

            // The bedding on the deep-end wall top: the reported
            // hay-bed-at-the-water's-edge shape.
            BlockPos beddingCell = new(basinMin.X, waterTop + 1, basinMin.Z - 1);
            PlaceFirstPartBlock("strawbedding", beddingCell);
            BlockPos beddingTopCell = beddingCell.UpCopy();
            BlockPos deepFloorCell = new(basinMin.X, basinMin.Y + 1, basinMin.Z);

            var player = await JoinPlayer("BedLedgeDrop");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            await player.TeleportTo(Pt(WedgeX, 9, WedgeZ - 1));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                "The default drop mode must place the vessel before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(beddingTopCell, 6, 5, VesselFirstPart);
            Assert.Single(placed);
            Assert.True(IsSameCell(placed[0], beddingTopCell),
                $"Vessel must land on the cell above the bedding {beddingTopCell}, found {FormatCells(placed)}. "
                + $"State: {DescribeDropoutAround(beddingTopCell, VesselFirstPart)}");

            var trace = await SettleAndTraceAsync(beddingTopCell, VesselFirstPart);
            var settled = CellsAroundWithFirstPart(deepFloorCell, 8, 7, VesselFirstPart);
            Assert.True(settled.Count == 1 && IsSameCell(settled[0], beddingTopCell),
                $"Aftermath: the reported slide does not reproduce under static vanilla conditions, "
                + $"so the vessel must stay on the cell above the ledge bedding {beddingTopCell}. "
                + $"End state: {DescribeDropoutAround(deepFloorCell, VesselFirstPart)}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        // ---- Pool geometry and aftermath observation ----

        /// <summary>
        /// Builds the wedge pool: a 2-wide (x), <see cref="WedgeLength"/>-long
        /// (z) basin whose rock floor steps up one block per z from the deep
        /// end at basinMin.Z, still water above every step up to a flat
        /// surface at basinMin.Y + <see cref="WedgeLength"/>. A rock ring
        /// seals the basin through the surface. Representative cells are
        /// asserted after a settle, so a row failure is a row assertion, not
        /// a fixture regression.
        /// </summary>
        private async Task BuildWedgePoolAsync(BlockPos basinMin)
        {
            int baseY = basinMin.Y - 1;
            int waterTop = basinMin.Y + WedgeLength;

            // Steps: rock floor top at basinMin.Y + offsetZ; water above it up
            // to the flat surface.
            for (int dz = 0; dz < WedgeLength; dz++)
            for (int dx = 0; dx < 2; dx++)
            {
                int floorTop = basinMin.Y + dz;
                for (int y = baseY; y <= floorTop; y++)
                    World.SetBlock(ShellCode, new BlockPos(basinMin.X + dx, y, basinMin.Z + dz));
                for (int y = floorTop + 1; y <= waterTop; y++)
                    World.SetBlock(WaterCode, new BlockPos(basinMin.X + dx, y, basinMin.Z + dz));
            }

            // Rock ring around the basin, up through the water surface.
            for (int x = basinMin.X - 1; x <= basinMin.X + 2; x++)
            for (int z = basinMin.Z - 1; z <= basinMin.Z + WedgeLength; z++)
            {
                bool isBasin = x >= basinMin.X && x <= basinMin.X + 1
                    && z >= basinMin.Z && z <= basinMin.Z + WedgeLength - 1;
                if (isBasin) continue;
                for (int y = baseY; y <= waterTop; y++)
                    World.SetBlock(ShellCode, new BlockPos(x, y, z));
            }

            await World.Ticks(20);

            AssertWedgeCell(WaterCode, basinMin.X, basinMin.Y + 1, basinMin.Z);       // deep floor-adjacent
            AssertWedgeCell(WaterCode, basinMin.X, waterTop, basinMin.Z);             // deep surface
            AssertWedgeCell(WaterCode, basinMin.X, basinMin.Y + 3, basinMin.Z + 2);   // middle step floor-adjacent
            AssertWedgeCell(ShellCode, basinMin.X, basinMin.Y + 2, basinMin.Z + 2);   // middle step floor
            AssertWedgeCell(ShellCode, basinMin.X, basinMin.Y + 3, basinMin.Z + 3);   // shallow step floor
            AssertWedgeCell(WaterCode, basinMin.X, waterTop, basinMin.Z + 3);         // shallow surface (1 deep)
            AssertWedgeCell(ShellCode, basinMin.X - 1, waterTop, basinMin.Z + 2);     // ring wall
        }

        private void AssertWedgeCell(string expectedCode, int x, int y, int z)
        {
            var code = World.BlockAt(new BlockPos(x, y, z)).Code?.ToString();
            Assert.True(code == expectedCode,
                $"Wedge cell ({x},{y},{z}) should be {expectedCode}, found {code}");
        }

        /// <summary>
        /// Places the first registry block whose code's first part matches -
        /// for fixtures whose exact code is not worth pinning (the vanilla
        /// bedding). Asserts the placed code for a self-documenting row
        /// failure if the registry resolves differently than expected.
        /// </summary>
        private void PlaceFirstPartBlock(string firstCodePart, BlockPos cell)
        {
            var block = FindBlockByFirstCodePart(firstCodePart);
            Assert.True(block != null, $"No {firstCodePart} block found in the block registry");
            var code = block!.Code!.ToString();
            World.SetBlock(code, cell);
            Assert.Equal(code, World.BlockAt(cell).Code?.ToString());
            AssertSolidBelow(cell);
        }

        private static bool IsSameCell(BlockPos a, BlockPos b)
            => a.X == b.X && a.Y == b.Y && a.Z == b.Z;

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
