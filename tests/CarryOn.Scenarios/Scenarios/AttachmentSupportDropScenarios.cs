using System;
using System.Threading.Tasks;
using Atlas.Api;
using Atlas.XUnit;
using CarryOn.API.Common.Models;
using CarryOn.Common.Models;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static CarryOn.Common.Models.CarryCodes;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Class W - dropped carried blocks that need specific support. Signs,
    /// torch holders and mold racks are wall-mounted in normal placement:
    /// vanilla's own placement flow enforces the wall, but a CARRY drop
    /// writes the block directly with a below-only support check and a
    /// random facing, so the block lands standing in the open with nothing
    /// behind it. The premise row pins the opt-in fixture (all three
    /// carryables are default-off) and the lone-sign acquire; the drop rows
    /// then pin where the placement puts each block and what the vanilla
    /// block simulation does with it afterwards. Cluster-attached sign
    /// children are NOT this class's subject - their drop placement is
    /// preflighted against their parent and pinned by the existing cluster
    /// rows.
    /// </summary>
    [Trait("area", "Drop")]
    [Trait("summary", "Dropped carried blocks that need wall support: with the opt-in attachment carryables seeded, lone sign, torch holder and mold rack drops land standing in the open with no wall behind them, and the rows trace what the vanilla block simulation does with the placed blocks.")]
    [AtlasDataFiles("fixtures/AttachmentCarryConfig", TargetPath = "ModConfig")]
    public class AttachmentSupportDropScenarios : DropModeScenarioBase
    {
        private const string TorchHolderFirstPart = "torchholder";
        private const string MoldRackFirstPart = "moldrack";

        /// <summary>
        /// W1 - the premise: the fixture enables the three default-off
        /// attachment carryables, and a lone wall sign - not a captured
        /// cluster child - picks up into the hands carry.
        /// </summary>
        [Trait("summary", "With the fixture enabling sign, torch holder and mold rack carrying, a lone wall sign picks up into the hands carry and consumes its fixture cell.")]
        [Trait("pins", "The opt-in attachment carryables are live under the seeded config, and the lone-sign acquire path works end to end.")]
        [Trait("role", "premise")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task LoneSignPickupIntoHands_WithAttachmentCarryEnabled()
        {
            AssertAttachmentPremise();

            BlockPos fixture = Pt(-14, 1, -10);
            var player = await JoinPlayer("SignPicker");
            var sign = FindWallSign();
            Assert.True(sign != null, "No wall sign block found in the block registry");
            var signFamily = sign!.Code!.FirstCodePart();

            await AcquireResolvedBlockAsync(player, fixture, sign!, signFamily, "wall sign");
            Assert.True(Carry.IsCarrySlotOccupied(player.Entity, CarrySlot.Hands),
                "The picked-up sign must occupy the hands carry slot");
        }

        /// <summary>
        /// W2 - the lone wall sign drop: the search's below-only support
        /// check has no notion of a wall, so the sign lands standing in the
        /// open with a random facing and nothing behind it. The pinned
        /// vanilla decompile fact says signs do not auto-break on neighbor
        /// change, so the aftermath expectation is that it stays floating -
        /// recoverable where it was placed, cosmetically wrong.
        /// </summary>
        [Trait("summary", "A dropped lone wall sign lands standing on the drop-spot cell with no wall behind it, and stays there through the settle window.")]
        [Trait("pins", "The drop placement ignores the block's own attachment requirement - the sign is placed floating in the open, and vanilla leaves it there (no auto-break), so the failure mode is wrong-placement, not loss.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior; whether an attachment-aware gate should refuse such placements is a Phase-2 design decision this row feeds.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task LoneSignDrop_PlacesStandingWithNoWall_ThenStays()
        {
            AssertAttachmentPremise();

            var sign = FindWallSign();
            Assert.True(sign != null, "No wall sign block found in the block registry");
            var signFamily = sign!.Code!.FirstCodePart();

            await DropAttachmentInOpenAsync("SignDropper", signFamily, "lone wall sign",
                (player, pos) => AcquireResolvedBlockAsync(player, pos, sign!, signFamily, "wall sign"));
        }

        /// <summary>
        /// W3 - the torch holder drop: the vanilla attachment-gate
        /// documentation names torches as the canonical attach-to-wall
        /// block. The drop places the holder standing in the open; the
        /// aftermath observes whether it stays floating like a sign or pops
        /// into item entities.
        /// </summary>
        [Trait("summary", "A dropped torch holder lands standing on the drop-spot cell with no wall behind it, and stays there through the settle window.")]
        [Trait("pins", "The drop placement ignores the holder's wall requirement, and vanilla leaves the placed holder floating - the torch-family aftermath answer to the attachment question.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior under the opt-in fixture; the aftermath half is the observed vanilla answer, not a maintainer preference.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task TorchHolderDrop_PlacesStandingWithNoWall_ThenStays()
        {
            AssertAttachmentPremise();

            var holder = FindCarryableByFirstCodePart(TorchHolderFirstPart);
            Assert.True(holder != null, $"No carryable {TorchHolderFirstPart} block found in the block registry");
            var holderFamily = holder!.Code!.FirstCodePart();

            await DropAttachmentInOpenAsync("TorchDrop", holderFamily, "torch holder",
                (player, pos) => AcquireResolvedBlockAsync(player, pos, holder!, holderFamily, "torch holder"));
        }

        /// <summary>
        /// W4 - the mold rack drop: the rack is a vertical (wall-mounted)
        /// rack in normal placement. The drop places it standing in the
        /// open with an empty inventory; the aftermath observes whether it
        /// stays floating or pops.
        /// </summary>
        [Trait("summary", "A dropped mold rack lands standing on the drop-spot cell with no wall behind it, and stays there through the settle window.")]
        [Trait("pins", "The drop placement ignores the rack's wall requirement, and vanilla leaves the placed rack floating - the rack aftermath answer to the attachment question.")]
        [Trait("role", "coverage")]
        [Trait("caveat", "Pins current behavior under the opt-in fixture; the aftermath half is the observed vanilla answer, not a maintainer preference.")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task MoldRackDrop_PlacesStandingWithNoWall_ThenStays()
        {
            AssertAttachmentPremise();

            var rack = FindCarryableByFirstCodePart(MoldRackFirstPart);
            Assert.True(rack != null, $"No carryable {MoldRackFirstPart} block found in the block registry");
            var rackFamily = rack!.Code!.FirstCodePart();

            await DropAttachmentInOpenAsync("RackDrop", rackFamily, "mold rack",
                (player, pos) => AcquireResolvedBlockAsync(player, pos, rack!, rackFamily, "mold rack"));
        }

        // ---- Shared plumbing for this class ----

        private void AssertAttachmentPremise()
        {
            Assert.True(Mod.Config.Carryables.Sign, "Fixture must enable sign carrying");
            Assert.True(Mod.Config.Carryables.TorchHolder, "Fixture must enable torch-holder carrying");
            Assert.True(Mod.Config.Carryables.MoldRack, "Fixture must enable mold-rack carrying");
            Assert.Equal(DropMode.EntityOnFailedPlacement, Mod.Config.CarriedBlockEntity.DropMode);
        }

        /// <summary>
        /// Drops the acquired attachment block in the open field and pins
        /// the shared contract: the placement succeeds (the below-only
        /// support check passes on open ground), the block lands standing on
        /// the dropping player's body-level cell with no wall behind it, and
        /// the vanilla block simulation's aftermath is traced and asserted.
        /// </summary>
        private async Task DropAttachmentInOpenAsync(
            string playerName, string firstCodePart, string label,
            System.Func<ITestPlayer, BlockPos, Task> acquireAt)
        {
            // The suite's embedded-stand convention: feet at the surface
            // cell, body level in the first air cell - which is exactly the
            // cell the below-only support check will accept.
            BlockPos dropSpot = Pt(-10, 0, -10);
            BlockPos placedCell = Pt(-10, 1, -10);
            var player = await JoinPlayer(playerName);
            await acquireAt(player, Pt(-14, 1, -10));

            await player.TeleportTo(dropSpot);
            using (SubscribeBlockDropped())
            {
                DropHands(player);
            }

            AssertCarryCleared(player);
            Assert.Single(Drops);
            Assert.True(Drops[0].BlockPlaced,
                $"The default drop mode must place the {label} before considering its fallback");
            Assert.Same(player.Entity, Drops[0].Entity);

            var placed = CellsAroundWithFirstPart(placedCell, 3, 2, firstCodePart);
            Assert.Single(placed);
            Assert.True(IsSameCell(placed[0], placedCell),
                $"{label} must land standing on the body-level cell {placedCell} - the search's "
                + "below-only support check has no notion of the wall the block normally requires. "
                + $"Found {FormatCells(placed)}.");

            var trace = await SettleAndTraceAsync(placedCell, firstCodePart);
            var settled = CellsAroundWithFirstPart(placedCell, 6, 5, firstCodePart);
            Assert.True(settled.Count == 1 && IsSameCell(settled[0], placedCell),
                $"Aftermath: the {label} must stay where it was placed - vanilla leaves "
                + "unsupported attachment blocks in place rather than popping them. "
                + $"End state: {DescribeDropoutAround(placedCell, firstCodePart)}. "
                + $"Trace: {string.Join(" || ", trace)}");
        }

        /// <summary>
        /// Finds a wall-attachment sign variant (the ClaimFootprintSign scan:
        /// class BlockSign, attachment variant "wall"). Guarantees the
        /// specimen is one whose normal placement requires a wall, whatever
        /// other sign variants the registry carries.
        /// </summary>
        private Block? FindWallSign()
        {
            foreach (var block in World.Api.World.Blocks)
            {
                if (block?.Code == null || block.Class != BlockClasses.Sign) continue;
                if (block.Variant == null) continue;
                if (!block.Variant.TryGetValue("attachment", out var attachment) || attachment != "wall") continue;
                return block;
            }
            return null;
        }
    }
}
