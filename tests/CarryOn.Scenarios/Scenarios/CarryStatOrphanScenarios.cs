using System;
using System.Threading.Tasks;
using Atlas.Api;
using Atlas.XUnit;
using CarryOn.API.Common.Models;
using CarryOn.Common.Models;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static CarryOn.Common.Models.CarryCodes;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Seam and persistence rows for the carry walk-speed / hunger-rate stat entries.
    /// <para>
    /// These rows pin the reload seam and characterise exactly what a CarryOn stat
    /// entry does across the engine's own save/load boundary
    /// (<see cref="EntityReload.SaveLoadInPlace"/>): the non-persistent walk entry is
    /// dropped by the save path while the persistent hunger entry and the carried tree
    /// survive. They drive the public manager seam, construct divergences through
    /// <see cref="CarryStatDivergence"/>, and boot the shipped <c>CrateOnBackConfig</c>
    /// fixture so <c>CarryablesOnBack.Crate</c> is true at conditioning time (the crate
    /// patch carries -0.3 walk / 0.3 hunger in hands and -0.3 walk / 0.4 hunger on the
    /// back).
    /// </para>
    /// </summary>
    [Trait("area", "Recondition")]
    [Trait("summary", "Reload-seam rows that characterise how a CarryOn walk-speed and hunger-rate stat entry behaves across the engine's save/load boundary.")]
    [AtlasDataFiles("fixtures/CrateOnBackConfig", TargetPath = "ModConfig")]
    public class CarryStatOrphanScenarios : CarryOnScenarioBase
    {
        private const string CrateCode = "game:crate";

        private void Place(string code, BlockPos pos)
        {
            World.SetBlock(code, pos);
            Assert.True(code == World.BlockAt(pos)?.Code?.ToString(),
                $"premise: {code} must resolve and place in the sandbox");
        }

        private static EntityBehaviorHunger Saturate(ITestPlayer player)
        {
            var hunger = player.Entity.GetBehavior<EntityBehaviorHunger>();
            Assert.True(hunger != null, "row premise: a survival player must carry the hunger behavior");
            hunger!.Saturation = (float)hunger.MaxSaturation;
            return hunger;
        }

        /// <summary>
        /// A live back carry writes the non-persistent walk entry into the watched tree, but
        /// the entity save path (<c>Entity.ToBytes(forClient:false)</c>) re-derives the tree
        /// from the dictionary and writes only persistent entries, so the walk entry is gone
        /// after a save/load while the carried tree survives. The penalty returns on rejoin
        /// through the join re-apply hook, not through the persisted stat.
        /// </summary>
        [Trait("summary", "A live back carry's non-persistent walk entry is dropped by the entity save path while the carried tree survives the round-trip.")]
        [Trait("pins", "The non-persistent walk entry does not land in the saved player entity; only the carried tree survives.")]
        [Trait("role", "coverage")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Reload_LiveCarry_WalkEntryDropped_CarryTreeSurvives()
        {
            var crateOnBack = Mod.Config.CarryablesOnBack.Crate;
            Mod.Config.CarryablesOnBack.Crate = true;
            try
            {
                BlockPos pos = World.Spawn.Offset(4, 1, 0);
                Place(CrateCode, pos);

                ITestPlayer player = await JoinPlayer("Tester");
                await player.TeleportTo(World.Spawn.Offset(2, 0, 2));

                Assert.True(Actions.PickUpIntoSlot(player.Entity, pos, CarrySlot.Back, out var failure) != null,
                    $"crate back pickup failed: {failure}");
                Assert.Equal(-0.3f, CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
                Assert.Equal(0.7f, EntityReload.WalkSpeed(player.Entity));

                EntityReload.SaveLoadInPlace(player.Entity);

                Assert.Null(EntityReload.TreeStat(player.Entity, Stats.WalkSpeed, CarrySlot.Back));
                Assert.Null(CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
                Assert.Equal(1f, EntityReload.WalkSpeed(player.Entity));
                Assert.True(CarryStatDivergence.HasCarrySlot(player.Entity, CarrySlot.Back),
                    "the carried tree must survive the save/load so the join hook can re-apply the penalty");
            }
            finally
            {
                Mod.Config.CarryablesOnBack.Crate = crateOnBack;
            }

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }

        /// <summary>
        /// A walk entry orphaned by a funnel-bypassing carried-tree clear is real in the live
        /// session (penalty with nothing carried) but does <b>not</b> survive a save/load,
        /// because the save path drops the non-persistent entry. This pins the boundary the
        /// orphan matrix must respect: the walk orphan is transient, so a "survives reload"
        /// assertion against it would be wrong.
        /// </summary>
        [Trait("summary", "A funnel-bypassed walk entry is a live in-session orphan but is dropped by the save path, so it does not survive a save/load.")]
        [Trait("pins", "The walk-speed orphan is transient across save/load; the save path strips the non-persistent entry.")]
        [Trait("role", "coverage")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Reload_OrphanWalkEntry_DoesNotSurviveSaveLoad()
        {
            var crateOnBack = Mod.Config.CarryablesOnBack.Crate;
            Mod.Config.CarryablesOnBack.Crate = true;
            try
            {
                BlockPos pos = World.Spawn.Offset(4, 1, 0);
                Place(CrateCode, pos);

                ITestPlayer player = await JoinPlayer("Tester");
                await player.TeleportTo(World.Spawn.Offset(2, 0, 2));

                Assert.True(Actions.PickUpIntoSlot(player.Entity, pos, CarrySlot.Back, out var failure) != null,
                    $"crate back pickup failed: {failure}");
                CarryStatDivergence.StripCarrySlotBypassingFunnel(player.Entity, CarrySlot.Back);

                Assert.False(CarryStatDivergence.HasCarrySlot(player.Entity, CarrySlot.Back));
                Assert.Equal(-0.3f, CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
                Assert.Equal(0.7f, EntityReload.WalkSpeed(player.Entity));

                EntityReload.SaveLoadInPlace(player.Entity);

                Assert.Null(CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
                Assert.Null(EntityReload.TreeStat(player.Entity, Stats.WalkSpeed, CarrySlot.Back));
                Assert.Equal(1f, EntityReload.WalkSpeed(player.Entity));
            }
            finally
            {
                Mod.Config.CarryablesOnBack.Crate = crateOnBack;
            }

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }

        /// <summary>
        /// The hunger-rate entry is written <c>persistent:true</c>, so - unlike the walk entry -
        /// it <b>does</b> survive a save/load even after its carried tree is cleared by a
        /// funnel-bypassing edit. This is the entry shape a cross-session orphan can actually
        /// have.
        /// </summary>
        [Trait("summary", "A funnel-bypassed hunger-rate entry (persistent:true) survives the save/load, unlike the non-persistent walk entry.")]
        [Trait("pins", "The persistent hunger-rate entry survives save/load while its carried tree is gone - the real cross-session orphan shape.")]
        [Trait("role", "coverage")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Reload_OrphanHungerEntry_SurvivesSaveLoad()
        {
            var hungerConfig = Mod.Config.CarryHungerRate;
            hungerConfig.HandsEnabled = true;
            try
            {
                BlockPos pos = World.Spawn.Offset(4, 1, 0);
                Place(CrateCode, pos);

                ITestPlayer player = await JoinPlayer("Tester");
                await player.TeleportTo(World.Spawn.Offset(2, 0, 2));
                Saturate(player);

                Assert.True(Actions.PickUpIntoHands(player.Entity, pos, out var failure) != null,
                    $"crate hands pickup failed: {failure}");
                Assert.Equal(0.3f, CarryStatDivergence.Hunger(player.Entity, CarrySlot.Hands));
                CarryStatDivergence.StripCarrySlotBypassingFunnel(player.Entity, CarrySlot.Hands);
                Assert.False(CarryStatDivergence.HasCarrySlot(player.Entity, CarrySlot.Hands));

                EntityReload.SaveLoadInPlace(player.Entity);

                Assert.Equal(0.3f, CarryStatDivergence.Hunger(player.Entity, CarrySlot.Hands));
                Assert.Equal(0.3f, EntityReload.TreeStat(player.Entity, Stats.HungerRate, CarrySlot.Hands));
            }
            finally
            {
                hungerConfig.HandsEnabled = false;
            }

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }
    }
}
