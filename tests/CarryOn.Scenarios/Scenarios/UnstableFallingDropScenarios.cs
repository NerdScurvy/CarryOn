using System;
using System.Linq;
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
    /// unstable-falling block behavior. The liquid-target rows (U3-U6c) pin
    /// the placement gate: such blocks dropped over or into water are never
    /// placed into liquid, onto a submerged seabed target, or anywhere they
    /// would sink. The drop search refuses those targets for
    /// unstable-falling blocks and keeps looking for the nearest solid
    /// support (the shore, pool rim, or a partial block); when none is
    /// reachable, the drop falls back to the carried-block entity near the
    /// player (pre-gate the block was placed into the top water layer and
    /// sank). The slab and bedding rows (U8-U12) are deliberately kept
    /// guards: vanilla itself accepts partial static support, the gate must
    /// not change that, and the rows stay in case vanilla behavior changes.
    /// Chests never carry the behavior, so the chest rows of
    /// GravityDropScenarios and the slab control here remain the controls
    /// for every vessel row.
    /// </summary>
    [Trait("area", "Drop")]
    [Trait("summary", "Dropped unstable-falling blocks and water: vessels and flowerpots dropped over flat, wedge-floored and open water are never placed into liquid or onto a submerged seabed, but land on reachable solid support or fall back to an entity near the player, while slab, bedding and attachment placements stay as vanilla accepts them.")]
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

        // Open water for the no-reachable-support fallback row (U6b): a
        // 9x9, 3-deep body. The drop search's default range-4 reach is
        // entirely water, so no shore or rim support is available.
        private const int OpenWaterX = 8;
        private const int OpenWaterZ = 8;
        private const int OpenWaterSize = 9;
        private const int OpenWaterDepth = 3;

        private const string SeagrassSectionCode = "game:aquatic-seagrass-green-section";

        // Aftermath observation: tick in windows and trace after each one,
        // so the vanilla block simulation's reaction is visible in the row's
        // failure output while the end-state assert is being pinned.
        // (Window constants, the cell/trace scans, and the settle loop live
        // on the shared base - the attachment class uses them too.)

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
        /// U3 - the vessel over-water row, post-gate: the drop search refuses
        /// liquid targets for an unstable-falling block and keeps looking for
        /// solid support. The pool rim is reachable, so the vessel lands there
        /// and is never placed into the water. (U6b pins the entity fallback
        /// for open water where no support is reachable.) What must not
        /// happen is a placement into the liquid that sinks - the pre-gate
        /// behavior this row pinned.
        /// </summary>
        [Trait("summary", "A vessel drop over a still-water pool lands on reachable solid support outside the water (the pool rim), is never placed into the liquid, and does not sink.")]
        [Trait("pins", "Liquid targets are refused for unstable-falling blocks, so the search falls through to solid support and never places a vessel into water (the pre-gate sink is prevented).")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Red-first against the pre-gate head: pre-fix the vessel placed into the top water layer and sank to the pool floor. Chest over-water rows must stay green.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropOverWater_NotPlacedInLiquid_DoesNotSink()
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
            Assert.Same(player.Entity, Drops[0].Entity);
            Assert.True(Drops[0].BlockPlaced,
                "The reachable pool rim must win over the entity fallback: the drop search must place the vessel on solid support");

            AssertPlacedOnSupportOutsideBasin(surfaceCenter, basinMin, 2, 2, poolTopY, 6, VesselFirstPart);
            AssertWaterCell(basinMin, poolTopY);       // the drop column stays water
            AssertWaterCell(basinMin, poolTopY - 1);   // and the layer below it
        }

        /// <summary>
        /// U4 - the flowerpot over-water row, post-gate: the liquid-target
        /// refusal holds for the whole unstable-falling family, not just
        /// vessels. The pot is not placed into water; it lands on the
        /// reachable solid support outside the basin (the pool rim).
        /// </summary>
        [Trait("summary", "A flowerpot drop over a still-water pool lands on reachable solid support outside the water (the pool rim), is never placed into the liquid, and does not sink.")]
        [Trait("pins", "The liquid-target refusal holds for the whole unstable-falling family, not just vessels.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Red-first against the pre-gate head: pre-fix the pot placed into the top water layer and sank to the pool floor.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task FlowerpotDropOverWater_NotPlacedInLiquid_DoesNotSink()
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
            Assert.Same(player.Entity, Drops[0].Entity);
            Assert.True(Drops[0].BlockPlaced,
                "The reachable pool rim must win over the entity fallback: the drop search must place the pot on solid support");

            AssertPlacedOnSupportOutsideBasin(surfaceCenter, basinMin, 2, 2, poolTopY, 6, FlowerpotFirstPart);
            AssertWaterCell(basinMin, poolTopY);
            AssertWaterCell(basinMin, poolTopY - 1);
        }

        /// <summary>
        /// U5 - the alive-player damage vector, post-gate: a sub-lethal hit
        /// above the hands threshold while standing over the pool drops the
        /// carried vessel through the same refused-search path - it lands on
        /// the reachable solid support, never into the water, and does not
        /// sink.
        /// </summary>
        [Trait("summary", "A 5-point hit above the hands threshold, taken while standing over a still-water pool, drops the carried vessel onto reachable solid support outside the water, never into the liquid.")]
        [Trait("pins", "The damage drop runs the same liquid-refusing search as a quick-drop: the alive-player exposure ends on dry support, not with a sinking placement.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Red-first against the pre-gate head: pre-fix the damage drop placed the vessel into the top water layer.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task DamageDropOverWater_NotPlacedInLiquid_DoesNotSink()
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
            Assert.Same(player.Entity, Drops[0].Entity);
            Assert.True(Drops[0].BlockPlaced,
                "The reachable pool rim must win over the entity fallback: the damage drop must place the vessel on solid support");

            AssertPlacedOnSupportOutsideBasin(surfaceCenter, basinMin, 2, 2, poolTopY, 6, VesselFirstPart);
            AssertWaterCell(basinMin, poolTopY);
            AssertWaterCell(basinMin, poolTopY - 1);
        }

        /// <summary>
        /// U6 - the wedge row, post-gate: a submerged drop over a stepped
        /// pool floor. The gate refuses liquid targets for the unstable
        /// vessel and keeps looking for solid support; the rim is reachable,
        /// so the drop lands there instead of on a submerged step-floor cell.
        /// (Pre-fix the vessel placed onto the deepest in-range step-floor
        /// cell and stayed - stable, but underwater.)
        /// </summary>
        [Trait("summary", "A submerged vessel drop over a wedge-floored pool lands on reachable solid support outside the water (the rim), not on the submerged step floor, and does not sink.")]
        [Trait("pins", "The liquid-target refusal covers the wedge's water cells for unstable-falling blocks (pre-fix it placed onto a submerged step-floor cell and stayed).")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Red-first against the pre-gate head: pre-fix the vessel placed onto the deepest in-range step-floor cell and stayed (a stable vanilla landing under water). The gate routes the drop to dry support on the rim instead.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropSubmergedOnWedge_NotPlacedInLiquid()
        {
            AssertPremise();

            BlockPos basinMin = Pt(WedgeX, 0, WedgeZ);
            await BuildWedgePoolAsync(basinMin);
            int waterTop = basinMin.Y + WedgeLength;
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
            Assert.Same(player.Entity, Drops[0].Entity);
            Assert.True(Drops[0].BlockPlaced,
                "The reachable wedge rim must win over the entity fallback: the drop search must place the vessel on solid support");

            AssertPlacedOnSupportOutsideBasin(dropSpot, basinMin, 2, WedgeLength, waterTop, 8, VesselFirstPart);
            AssertWaterCell(basinMin, waterTop, 2);   // the drop column stays water
        }

        /// <summary>
        /// U6b - the fallback row: open water with no solid support inside
        /// the drop search's reach. The gate refuses the water cells and the
        /// search finds nothing to stand on, so the default
        /// EntityOnFailedPlacement path spawns the carried-block entity near
        /// the player (normal gravity resolution floats it at the water
        /// surface). Pre-gate the vessel was placed into the top water layer
        /// and sank to the bottom.
        /// </summary>
        [Trait("summary", "A vessel drop over open water with no reachable solid support falls back to one carried-block entity near the player, floating at the water surface; no vessel is placed into the water and no items spill.")]
        [Trait("pins", "When the liquid gate refuses every candidate, the default drop mode reaches the existing entity fallback near the player instead of losing the vessel in the water.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Red-first against the pre-gate head: pre-fix the vessel placed into the top water layer and sank. Needs both the liquid-target gate and the submerged-target check: open water with no shore is the fallback contract, not the shore path.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropOverOpenWater_LandsEntityNearPlayer_NotIntoLiquid()
        {
            AssertPremise();

            BlockPos waterMin = Pt(OpenWaterX, 0, OpenWaterZ);
            await BuildOpenWaterAsync(waterMin, OpenWaterSize, OpenWaterDepth);
            int surfaceY = waterMin.Y + OpenWaterDepth - 1;
            int centerX = waterMin.X + OpenWaterSize / 2;
            int centerZ = waterMin.Z + OpenWaterSize / 2;
            BlockPos surfaceCenter = new(centerX, surfaceY, centerZ);

            var player = await JoinPlayer("OpenWaterDropper");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            // Hover five cells above the surface: the search's radius stays
            // inside the open water, so no shore or rim support is reachable.
            await player.TeleportTo(new BlockPos(centerX, surfaceY + 5, centerZ));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.Same(player.Entity, Drops[0].Entity);
            Assert.False(Drops[0].BlockPlaced,
                "No solid support is reachable over open water, so the drop must take the entity fallback");

            var entities = CarriedBlockEntitiesAround(surfaceCenter, 6);
            Assert.True(entities.Count == 1,
                $"Expected exactly one carried-block entity near the drop, found {entities.Count}. "
                + $"State: {DescribeDropoutAround(surfaceCenter, VesselFirstPart)}");
            var entity = entities[0];
            Assert.True(entity.Pos.Y >= surfaceY + 0.5 && entity.Pos.Y <= surfaceY + 0.506,
                $"Fallback entity must float at the water surface ~{surfaceY + 0.5:F2}, found {entity.Pos.Y:F2}");

            var playerCell = player.Entity.Pos.AsBlockPos;
            var entityCell = entity.Pos.AsBlockPos;
            Assert.True(Math.Abs(entityCell.X - playerCell.X) <= 2 && Math.Abs(entityCell.Z - playerCell.Z) <= 2,
                $"Fallback entity must spawn near the player ({playerCell}), found {entityCell}");

            Assert.Empty(CellsAroundWithFirstPart(surfaceCenter, 6, 6, VesselFirstPart));
            Assert.Equal(0, CountItemEntitiesAround(surfaceCenter, 6));
            AssertWaterCell(waterMin, surfaceY, OpenWaterSize / 2);
        }

        /// <summary>
        /// U6c - the submerged-target row: the pool floor is covered with a
        /// water plant (seagrass), which is replaceable and passable but not
        /// liquid. The target-cell liquid check alone would accept it (solid
        /// floor below), place the vessel on the seabed and leave it at the
        /// bottom of the water column. The submerged-target check refuses it
        /// too, so the drop lands on the reachable rim and the seagrass stays
        /// untouched.
        /// </summary>
        [Trait("summary", "A vessel drop over a seagrass-covered pool floor is not placed on the submerged seabed; it lands on the reachable rim, and the seagrass and water cells stay intact.")]
        [Trait("pins", "The gate covers submerged non-liquid targets (seagrass), not only the top water cell: an unstable block never ends up at the bottom of the water column.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Red-first against the liquid-target-only head: the seagrass cell is replaceable with solid support below, so the vessel was placed on the seabed. The submerged-target check is what routes it to the rim.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task VesselDropOverSeagrassBed_NotPlacedOnSeabed_LandsOnRim()
        {
            AssertPremise();

            BlockPos basinMin = Pt(PoolX, 0, PoolZ);
            await BuildWaterPool(basinMin, PoolDepth);
            int poolTopY = basinMin.Y + PoolDepth - 1;
            BlockPos surfaceCenter = new(basinMin.X, poolTopY, basinMin.Z);

            PlaceSeagrassBed(basinMin, 2, 2);
            var player = await JoinPlayer("SeagrassDropper");
            await AcquireVesselAsync(player, Pt(24, 1, 18));

            await player.TeleportTo(Pt(PoolX, 6, PoolZ));
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.Same(player.Entity, Drops[0].Entity);
            Assert.True(Drops[0].BlockPlaced,
                "The reachable pool rim must win over the entity fallback: the drop search must place the vessel on solid support");

            AssertPlacedOnSupportOutsideBasin(surfaceCenter, basinMin, 2, 2, poolTopY, 6, VesselFirstPart);
            AssertSeagrassBed(basinMin, 2, 2);
            AssertWaterCell(basinMin, poolTopY);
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
        [Trait("caveat", "Pins current behavior: partial-height slab support is accepted by both the placement search and vanilla; the liquid-target gate deliberately leaves slab placement untouched, and the stability half is the vanilla answer it must preserve.")]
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
        [Trait("caveat", "Pins current behavior: partial-height slab support is accepted by both the placement search and vanilla; the liquid-target gate deliberately leaves slab placement untouched, and the stability half is the vanilla answer it must preserve.")]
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
        [Trait("caveat", "Pins current behavior: partial-height bedding support is accepted by both the placement search and vanilla; the liquid-target gate deliberately leaves bedding placement untouched, and the stability half is the vanilla answer it must preserve.")]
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
        [Trait("caveat", "Pins current behavior: the placement half records vanilla's acceptance of partial static support; the stability half records the vanilla answer, which keeps the fix scoped to the liquid/submerged-target case.")]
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

        // The aftermath-observation helpers (cell scans, trace, settle loop,
        // IsSameCell) live on the shared base - the attachment class uses
        // them too.

        /// <summary>Asserts a pool water cell is still water (no placement into it).</summary>
        private void AssertWaterCell(BlockPos basinMin, int y, int dzOffset = 0)
        {
            var code = World.BlockAt(new BlockPos(basinMin.X, y, basinMin.Z + dzOffset)).Code?.ToString();
            Assert.True(code == WaterCode,
                $"Water cell ({basinMin.X},{y},{basinMin.Z + dzOffset}) must stay water, found {code}");
        }

        /// <summary>
        /// Pins the gate's shore outcome: the unstable-falling block is placed
        /// on solid support outside the basin and never into the liquid, with
        /// no entity or item fallback. The dedicated rows U6b (no reachable
        /// support) and U6c (submerged seabed target) pin the other side.
        /// </summary>
        private void AssertPlacedOnSupportOutsideBasin(
            BlockPos center, BlockPos basinMin, int basinWidthX, int basinWidthZ,
            int surfaceY, int yRadius, string firstCodePart)
        {
            var placed = CellsAroundWithFirstPart(center, 6, yRadius, firstCodePart);
            Assert.True(placed.Count == 1,
                $"Expected exactly one placed {firstCodePart} block on solid support, found {FormatCells(placed)}. "
                + $"State: {DescribeDropoutAround(center, firstCodePart)}");

            var cell = placed[0];
            bool insideFootprint = cell.X >= basinMin.X && cell.X < basinMin.X + basinWidthX
                && cell.Z >= basinMin.Z && cell.Z < basinMin.Z + basinWidthZ;
            Assert.True(!insideFootprint || cell.Y > surfaceY,
                $"Placed {firstCodePart} at {cell} is inside the basin at/below the water surface y={surfaceY}; "
                + $"the liquid/submerged-target gate did not hold. State: {DescribeDropoutAround(center, firstCodePart)}");

            Assert.Empty(CarriedBlockEntitiesAround(center, 4));
            Assert.Equal(0, CountItemEntitiesAround(center, 4));
        }

        /// <summary>
        /// Builds a square open-water body with no rim or shore inside the
        /// drop search's radius-2 reach: the fallback row's fixture.
        /// </summary>
        private async Task BuildOpenWaterAsync(BlockPos min, int size, int depth)
        {
            int topY = min.Y + depth - 1;
            for (int x = min.X; x < min.X + size; x++)
            for (int z = min.Z; z < min.Z + size; z++)
            for (int y = min.Y; y <= topY; y++)
                World.SetBlock(WaterCode, new BlockPos(x, y, z));

            await World.Ticks(20);

            int centerX = min.X + size / 2;
            int centerZ = min.Z + size / 2;
            Assert.Equal(WaterCode, World.BlockAt(new BlockPos(centerX, topY, centerZ)).Code?.ToString());
            Assert.Equal(WaterCode, World.BlockAt(new BlockPos(min.X, topY, min.Z)).Code?.ToString());
        }

        /// <summary>
        /// Covers the pool floor with seagrass: a replaceable, passable,
        /// non-liquid target that the target-cell liquid check alone would
        /// accept (solid floor below).
        /// </summary>
        private void PlaceSeagrassBed(BlockPos basinMin, int widthX, int widthZ)
        {
            var block = FindBlockByFirstCodePart("aquatic", SeagrassSectionCode);
            Assert.True(block != null, $"No {SeagrassSectionCode} block found in the block registry");

            for (int dx = 0; dx < widthX; dx++)
            for (int dz = 0; dz < widthZ; dz++)
                World.SetBlock(SeagrassSectionCode, new BlockPos(basinMin.X + dx, basinMin.Y, basinMin.Z + dz));

            AssertSeagrassBed(basinMin, widthX, widthZ);
        }

        /// <summary>Asserts the pool-floor seagrass survived the drop untouched.</summary>
        private void AssertSeagrassBed(BlockPos basinMin, int widthX, int widthZ)
        {
            for (int dx = 0; dx < widthX; dx++)
            for (int dz = 0; dz < widthZ; dz++)
            {
                var cell = new BlockPos(basinMin.X + dx, basinMin.Y, basinMin.Z + dz);
                var code = World.BlockAt(cell).Code?.ToString();
                Assert.True(code == SeagrassSectionCode,
                    $"Seagrass at {cell} must stay untouched (no vessel placed on the submerged seabed), found {code}. "
                    + $"State: {DescribeDropoutAround(cell, VesselFirstPart)}");
            }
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
