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
    /// Seam, persistence, and discriminator rows for the carry walk-speed / hunger-rate
    /// stat entries.
    /// <para>
    /// The persistence rows pin the reload seam and characterise exactly what a CarryOn
    /// stat entry does across the engine's own save/load boundary
    /// (<see cref="EntityReload.SaveLoadInPlace"/>): the non-persistent walk entry is
    /// dropped by the save path while the persistent hunger entry and the carried tree
    /// survive. The discriminator rows pin the documented live values (a legitimate back
    /// carry blends to 0.85, both slots plus a worn-armour modifier reach 0.55, and
    /// allowing sprint no longer suppresses the penalty) so a rebalance is never mistaken
    /// for an orphan. They drive the public manager seam, construct divergences through
    /// <see cref="CarryStatDivergence"/>, and boot the shipped <c>CrateOnBackConfig</c>
    /// fixture so <c>CarryablesOnBack.Crate</c> is true at conditioning time (the crate
    /// patch carries -0.3 walk / 0.3 hunger in hands and -0.3 walk / 0.4 hunger on the
    /// back).
    /// </para>
    /// </summary>
    [Trait("area", "Recondition")]
    [Trait("summary", "Reload-seam and discriminator rows for the carry walk-speed and hunger-rate stat entries: what survives the engine save/load boundary, and the documented live penalty values that separate a real carry from an orphan.")]
    [AtlasDataFiles("fixtures/CrateOnBackConfig", TargetPath = "ModConfig")]
    public class CarryStatOrphanScenarios : CarryOnScenarioBase
    {
        private const string CrateCode = "game:crate";
        private const string ChestCode = "game:chest-east";

        private void Place(string code, BlockPos pos)
        {
            World.SetBlock(code, pos);
            Assert.True(code == World.BlockAt(pos)?.Code?.ToString(),
                $"premise: {code} must resolve and place in the sandbox");
        }

        private Task ReconcileLive(int ticks = 15)
        {
            return World.Ticks(ticks);
        }

        private Task ReconcileLiveUntil(Func<bool> predicate, int timeoutTicks = 60)
        {
            return World.Until(predicate, timeoutTicks);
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

        /// <summary>
        /// A live, legitimate non-crate back carry lands the documented back penalty, so the
        /// blended walk speed drops to 0.85 with nothing wrong. This is the control that
        /// separates a real carry penalty (or the 1.x-&gt;2.0 rebalance) from an orphan, which
        /// is a penalty that survives with nothing carried.
        /// </summary>
        [Trait("summary", "A chest carried on the back blends the walk speed to 0.85 (-0.15) - the documented live penalty while legitimately carrying.")]
        [Trait("pins", "A live carry's penalty is the documented default value, not an orphan.")]
        [Trait("role", "control")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Discriminator_LiveBackCarry_BlendsToDocumentedPenalty()
        {
            BlockPos pos = World.Spawn.Offset(2, 1, 0);
            Place(ChestCode, pos);

            ITestPlayer player = await JoinPlayer("Tester");
            await player.TeleportTo(World.Spawn.Offset(3, 0, 2));

            Assert.True(Actions.PickUpIntoSlot(player.Entity, pos, CarrySlot.Back, out var failure) != null,
                $"chest back pickup failed: {failure}");
            Assert.Equal(-0.15f, CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f,
                "a legitimate back carry must blend the walk speed to 0.85");

            Actions.Drop(player.Entity, CarrySlot.Back);
            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 1f) < 0.0001f,
                "dropping the carry must return the blended walk speed to 1");

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }

        /// <summary>
        /// The reachable floor while legitimately carrying: both slots occupied (hands -0.25,
        /// back -0.15) plus a simulated worn-armour -0.05 blends to 0.55. This pins that 0.55
        /// is reachable without any orphan, so a report quoting ~55% is not by itself a bug
        /// (the fourth writer is a foreign <c>wearablemod</c> entry, not a CarryOn slot code).
        /// </summary>
        [Trait("summary", "Both carry slots plus a simulated worn-armour -0.05 blend the walk speed to 0.55 while legitimately carrying - the reachable floor, no orphan required.")]
        [Trait("pins", "0.55 is reachable from legitimate carries plus a foreign wearable modifier, so the value alone does not indicate an orphan.")]
        [Trait("role", "control")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Discriminator_BothSlotsPlusArmour_ReachesReachableFloor()
        {
            BlockPos handsPos = World.Spawn.Offset(2, 1, 0);
            BlockPos backPos = World.Spawn.Offset(4, 1, 0);
            Place(ChestCode, handsPos);
            Place(ChestCode, backPos);

            ITestPlayer player = await JoinPlayer("Tester");
            await player.TeleportTo(World.Spawn.Offset(3, 0, 2));

            Assert.True(Actions.PickUpIntoHands(player.Entity, handsPos, out var handsFailure) != null,
                $"chest hands pickup failed: {handsFailure}");
            Assert.True(Actions.PickUpIntoSlot(player.Entity, backPos, CarrySlot.Back, out var backFailure) != null,
                $"chest back pickup failed: {backFailure}");

            player.Entity.Stats.Set(Stats.WalkSpeed, "wearablemod", -0.05f, persistent: false);

            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.55f) < 0.0001f,
                "both carry slots plus a worn-armour -0.05 must blend the walk speed to 0.55");

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }

        /// <summary>
        /// The 2.0 sprint decoupling: allowing sprint while carrying no longer suppresses the
        /// walk penalty (1.x zeroed it when <c>AllowSprintWhileCarrying</c> was true). With
        /// <c>BackAllowSprint=true</c> the back carry still writes its -0.15 entry.
        /// </summary>
        [Trait("summary", "With CarryWalkSpeed.BackAllowSprint true, a back carry still writes its -0.15 walk entry and blends to 0.85 - allowing sprint no longer suppresses the penalty.")]
        [Trait("pins", "Sprint permission and the walk penalty are decoupled in 2.0; allowing sprint does not zero the penalty.")]
        [Trait("role", "control")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Discriminator_SprintAllowed_PenaltyStillApplies()
        {
            var walkConfig = Mod.Config.CarryWalkSpeed;
            var original = walkConfig.BackAllowSprint;
            walkConfig.BackAllowSprint = true;
            try
            {
                BlockPos pos = World.Spawn.Offset(2, 1, 0);
                Place(ChestCode, pos);

                ITestPlayer player = await JoinPlayer("Tester");
                await player.TeleportTo(World.Spawn.Offset(3, 0, 2));

                Assert.True(Actions.PickUpIntoSlot(player.Entity, pos, CarrySlot.Back, out var failure) != null,
                    $"chest back pickup failed: {failure}");
                Assert.Equal(-0.15f, CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
                Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f,
                    "allowing sprint while carrying must not suppress the walk penalty");

                Actions.Drop(player.Entity, CarrySlot.Back);
            }
            finally
            {
                walkConfig.BackAllowSprint = original;
            }

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }

        /// <summary>B1 (red-live): interrupted remove leaves a live walk orphan; live reconcile must clear it → blended becomes 1.00.</summary>
        [Trait("summary", "Interrupted remove leaves a live walk orphan; live reconcile must clear it.")]
        [Trait("pins", "Live orphan phantom penalty cleared by reconcile (red-first).")]
        [Trait("role", "orphan")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Orphan_InterruptedRemove_WalkClearedByLiveReconcile()
        {
            BlockPos pos = World.Spawn.Offset(2, 1, 0);
            Place(ChestCode, pos);

            ITestPlayer player = await JoinPlayer("Tester");
            await player.TeleportTo(World.Spawn.Offset(3, 0, 2));

            Assert.True(Actions.PickUpIntoSlot(player.Entity, pos, CarrySlot.Back, out var f1) != null, $"pickup failed: {f1}");
            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f);
            CarryStatDivergence.StripCarrySlotBypassingFunnel(player.Entity, CarrySlot.Back);
            Assert.False(CarryStatDivergence.HasCarrySlot(player.Entity, CarrySlot.Back));
            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f, "phantom penalty present live");

            await ReconcileLiveUntil(() => Math.Abs(EntityReload.WalkSpeed(player.Entity) - 1f) < 0.0001f, 60);

            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 1f) < 0.0001f);
            Assert.Null(CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
            await Task.CompletedTask;
        }

        /// <summary>B2 (red-live): pure walk orphan injected with no carry tree; live reconcile must clear → 1.00.</summary>
        [Trait("summary", "Pure walk orphan with no carry tree must be cleared by live reconcile.")]
        [Trait("pins", "Live reconcile removes stat when no carry tree exists.")]
        [Trait("role", "orphan")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Orphan_PureWalkStatNoTree_ClearedByLiveReconcile()
        {
            ITestPlayer player = await JoinPlayer("Tester");
            await player.TeleportTo(World.Spawn.Offset(3, 0, 2));

            CarryStatDivergence.InjectStatWithoutCarry(player.Entity, CarrySlot.Back, Stats.WalkSpeed, -0.15f);
            Assert.False(CarryStatDivergence.HasCarrySlot(player.Entity, CarrySlot.Back));
            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f);

            await ReconcileLiveUntil(() => Math.Abs(EntityReload.WalkSpeed(player.Entity) - 1f) < 0.0001f, 60);

            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 1f) < 0.0001f);
            Assert.Null(CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
            await Task.CompletedTask;
        }

        /// <summary>B6 (red, cross-session): hunger orphan persists across load; live reconcile must clear it → null.</summary>
        [Trait("summary", "Hunger orphan (persistent) must be cleared by reconcile after load boundary.")]
        [Trait("pins", "Cross-session hunger orphan cleared by reconcile.")]
        [Trait("role", "orphan")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Orphan_HungerPersistsAcrossLoad_ClearedByReconcile()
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

                await ReconcileLiveUntil(() => CarryStatDivergence.Hunger(player.Entity, CarrySlot.Hands) == null, 60);

                Assert.Null(CarryStatDivergence.Hunger(player.Entity, CarrySlot.Hands));
                Assert.Null(EntityReload.TreeStat(player.Entity, Stats.HungerRate, CarrySlot.Hands));
            }
            finally
            {
                hungerConfig.HandsEnabled = false;
            }

            await Task.CompletedTask;
        }

        /// <summary>B4 (red): tree present, stat absent (post-load); reconcile must re-apply → 0.85 for chest back.</summary>
        [Trait("summary", "Missing walk penalty (tree present, stat absent) must be re-applied by reconcile after load.")]
        [Trait("pins", "Reconcile re-applies stat from readable carry tree.")]
        [Trait("role", "orphan")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Orphan_MissingPenalty_ReAppliedByReconcileAfterLoad()
        {
            BlockPos pos = World.Spawn.Offset(2, 1, 0);
            Place(ChestCode, pos);

            ITestPlayer player = await JoinPlayer("Tester");
            await player.TeleportTo(World.Spawn.Offset(3, 0, 2));

            Assert.True(Actions.PickUpIntoSlot(player.Entity, pos, CarrySlot.Back, out var f1) != null, $"pickup failed: {f1}");
            EntityReload.SaveLoadInPlace(player.Entity);
            Assert.Null(CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 1f) < 0.0001f);

            await ReconcileLiveUntil(() => Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f, 60);

            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f);
            Assert.NotNull(CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
            await Task.CompletedTask;
        }

        /// <summary>C4 (control, green): live carry must not be cleared by reconcile.</summary>
        [Trait("summary", "Live carry survives reconcile (no over-clear).")]
        [Trait("pins", "Reconcile does not clear a legitimate live carry.")]
        [Trait("role", "control")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Control_LiveCarry_SurvivesReconcile()
        {
            BlockPos pos = World.Spawn.Offset(2, 1, 0);
            Place(ChestCode, pos);

            ITestPlayer player = await JoinPlayer("Tester");
            await player.TeleportTo(World.Spawn.Offset(3, 0, 2));

            Assert.True(Actions.PickUpIntoSlot(player.Entity, pos, CarrySlot.Back, out var f1) != null, $"pickup failed: {f1}");
            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f);

            await ReconcileLive(15);

            Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.85f) < 0.0001f);
            await Task.CompletedTask;
        }

        /// <summary>B8 (red): wholesale tree clear leaves walk orphan live → cleared by reconcile; hunger cross-session cleared.</summary>
        [Trait("summary", "Wholesale tree clear creates live walk orphan and cross-session hunger orphan; both cleared by reconcile.")]
        [Trait("pins", "Non-funnel tree clear reconciled across both walk and hunger.")]
        [Trait("role", "orphan")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task Orphan_WholesaleTreeClear_Reconciled()
        {
            var hungerConfig = Mod.Config.CarryHungerRate;
            hungerConfig.HandsEnabled = true;
            try
            {
                BlockPos posH = World.Spawn.Offset(2, 1, 0);
                BlockPos posB = World.Spawn.Offset(4, 1, 0);
                Place(CrateCode, posH);
                Place(CrateCode, posB);

                ITestPlayer player = await JoinPlayer("Tester");
                await player.TeleportTo(World.Spawn.Offset(3, 0, 2));
                Saturate(player);

                Assert.True(Actions.PickUpIntoHands(player.Entity, posH, out var f2) != null, $"hands failed: {f2}");
                Assert.True(Actions.PickUpIntoSlot(player.Entity, posB, CarrySlot.Back, out var f3) != null, $"back failed: {f3}");
                Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.4f) < 0.0001f);

                // Clear entire carried tree wholesale, bypassing funnels
                var carriedRoot = player.Entity.WatchedAttributes.GetTreeAttribute(AttributeKeys.Watched.EntityCarried);
                if (carriedRoot != null)
                {
                    player.Entity.WatchedAttributes.RemoveAttribute(AttributeKeys.Watched.EntityCarried);
                    player.Entity.WatchedAttributes.MarkPathDirty(AttributeKeys.Watched.EntityCarried);
                }
                Assert.False(CarryStatDivergence.HasCarrySlot(player.Entity, CarrySlot.Hands));
                Assert.False(CarryStatDivergence.HasCarrySlot(player.Entity, CarrySlot.Back));
                Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 0.4f) < 0.0001f, "walk phantom present live");
                Assert.Equal(0.3f, CarryStatDivergence.Hunger(player.Entity, CarrySlot.Hands));

                // Live reconcile clears both the walk phantom and the hunger phantom, on every
                // slot, now that nothing is carried.
                await ReconcileLiveUntil(() => Math.Abs(EntityReload.WalkSpeed(player.Entity) - 1f) < 0.0001f, 60);
                Assert.True(Math.Abs(EntityReload.WalkSpeed(player.Entity) - 1f) < 0.0001f);
                Assert.Null(CarryStatDivergence.Walk(player.Entity, CarrySlot.Hands));
                Assert.Null(CarryStatDivergence.Walk(player.Entity, CarrySlot.Back));
                Assert.Null(CarryStatDivergence.Hunger(player.Entity, CarrySlot.Hands));
                Assert.Null(CarryStatDivergence.Hunger(player.Entity, CarrySlot.Back));
            }
            finally
            {
                hungerConfig.HandsEnabled = false;
            }

            await Task.CompletedTask;
        }
    }
}
