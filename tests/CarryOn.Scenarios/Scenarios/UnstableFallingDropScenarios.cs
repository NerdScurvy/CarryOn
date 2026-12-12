using System;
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
    /// helper - the inputs the replication rows (drops over water, wedge
    /// floors and slabs) build on. Chests never carry the behavior, so the
    /// chest rows of GravityDropScenarios remain the control for every
    /// vessel row here.
    /// </summary>
    [Trait("area", "Drop")]
    [Trait("summary", "Dropped carried blocks on unstable support: premise rows pin which default-carryable blocks carry the vanilla unstable-falling behavior and that the vessel acquire helper works, ahead of replication rows dropping those blocks over water, wedge floors and slabs.")]
    public class UnstableFallingDropScenarios : DropModeScenarioBase
    {
        private const string FlowerpotFirstPart = "flowerpot";
        private const string PlanterFirstPart = "clayplanter";
        private const string PlanterExactCode = "game:clayplanter-blue-fired";
        private const string LootVesselFirstPart = "lootvessel";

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
