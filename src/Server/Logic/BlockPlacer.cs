using System;
using System.Collections.Generic;
using System.Linq;
using CarryOn.API.Common.Models;
using CarryOn.Utility;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace CarryOn.Server.Logic
{
    public class BlockPlacer
    {

        public ICoreAPI Api { get; }

        public Random Rand => Api.World.Rand;

        public IBlockAccessor BlockAccessor => Api.World?.BlockAccessor ?? throw new InvalidOperationException("BlockAccessor not available before world init");

        public BlockPlacer(ICoreAPI api)
        {
            Api = api ?? throw new ArgumentNullException(nameof(api));
        }

        /// <summary>
        /// Finds all connected passable blocks (air, liquids and rain permeable) within a given radius.
        /// Uses BFS flood-fill from startPos.
        /// </summary>
        public HashSet<BlockPos> GetAccessibleArea(BlockPos startPos, int maxDistance)
        {
            var visited = new HashSet<BlockPos>();
            var queue = new Queue<BlockPos>();

            queue.Enqueue(startPos);
            visited.Add(startPos);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var neighbor in GetNeighbors(current))
                {
                    var block = BlockAccessor.GetBlock(neighbor);
                    if (!visited.Contains(neighbor) &&
                        IsPassable(block, neighbor) &&
                        startPos.DistanceTo(neighbor) <= maxDistance)
                    {
                        visited.Add(neighbor);
                        queue.Enqueue(neighbor);
                    }
                }
            }

            return visited;
        }

        /// <summary>
        /// Get a valid placement position for a block with gravity consideration.
        /// </summary>
        private BlockSelection? GetValidPlacementWithGravity(Block droppedBlock, BlockPos startPos)
        {
            for (int y = startPos.Y; y >= 0; y--)
            {
                var pos = new BlockPos(startPos.X, y, startPos.Z);
                var block = BlockAccessor.GetBlock(pos);
                if (!IsPassable(block, pos)) break; // Stop if we hit a non-passable block

                // Check if we can place the block here
                var blockSelection = CheckCanPlaceBlock(droppedBlock, pos);
                if (blockSelection != null)
                {
                    return blockSelection;
                }
            }

            return null;
        }

        /// <summary>
        /// Find the closest valid placement for a chest around the player.
        /// Priority: directly under player, then nearby accessible air blocks (down first, then sides, then up).
        /// </summary>
        public BlockSelection? FindBlockPlacement(Block droppedBlock, BlockPos centrePos, int searchRadius)
        {

            var accessible = GetAccessibleArea(centrePos, searchRadius);

            List<BlockPos> candidates = accessible.ToList();

            candidates.Sort((a, b) => ComparePlacementDistance(a, b, centrePos));

            foreach(var candidate in candidates)
            {
                var placement = GetValidPlacementWithGravity(droppedBlock, candidate);
                if (placement != null)
                {
                    Api.Logger.Debug("Found valid placement at {0}", candidate);
                    return placement;
                }
            }

            return null;

        }

        /// <summary>
        /// Finds a valid placement position for a cluster (parent + attached children).
        /// Checks that all child positions are valid, applying the placement-facing rotation
        /// exactly as the placement service does. This is entity-free: drop placement searches
        /// for any fitting location + facing rather than placing relative to an entity's yaw.
        /// </summary>
        public BlockSelection? FindClusterPlacement(CarriedBlock carriedBlock, BlockPos centrePos, int searchRadius)
        {
            var parentBlock = carriedBlock.Block;
            var children = carriedBlock.AttachedBlocks;

            var accessible = GetAccessibleArea(centrePos, searchRadius);

            var candidates = accessible.ToList();
            candidates.Sort((a, b) => ComparePlacementDistance(a, b, centrePos));

            foreach (var candidate in candidates)
            {
                var placement = GetValidPlacementWithGravity(parentBlock, candidate);
                if (placement == null) continue;

                // Use the gravity-adjusted position (placement.Position may be lower than candidate)
                var parentPos = placement.Position;

                // Check that all child positions are valid
                if (children != null)
                {
                    // Match TryPlaceDown: validate under the rotation implied by the placement's
                    // facing, using the entity-free rotation helper.
                    var rotationSteps = CarryRotationHelper.EstimateMeshAngleRotation(
                        carriedBlock.OriginalMeshAngle ?? 0f,
                        placement.Face);

                    bool allChildrenValid = true;
                    foreach (var child in children)
                    {
                        var rotatedOffset = CarryRotationHelper.RotateOffset(child.RelativeOffset, rotationSteps);
                        var childPos = parentPos.Copy();
                        childPos.Add(rotatedOffset);
                        if (!BlockAccessor.IsValidPos(childPos))
                        {
                            allChildrenValid = false;
                            break;
                        }
                        var childBlock = BlockAccessor.GetBlock(childPos);
                        if (!childBlock.IsReplacableBy(child.Block))
                        {
                            allChildrenValid = false;
                            break;
                        }
                    }
                    if (!allChildrenValid) continue;
                }

                return placement;
            }

            return null;
        }

        /// <summary>
        /// Check if a block is passable (air, liquid, rain permeable or an open door/trapdoor).
        /// This is a placement-validation concern: it resolves multiblock origins and
        /// honors door/trapdoor open state. It is deliberately separate from the shared
        /// <see cref="CarryOn.Utility.BlockCollisionUtils.IsPassable"/>, which answers a
        /// different question - whether an entity can occupy/fall through a space during
        /// gravity resolution.
        /// </summary>
        /// <param name="block">The block to check.</param>
        /// <param name="pos">The position of the block, used for multiblock resolution.</param>
        /// <returns>Whether the block can be treated as passable when placing into it.</returns>
        private bool IsPassable(Block block , BlockPos pos)
        {

            var multiblockOrigin = MultiblockUtils.GetMultiblockOriginSelection(BlockAccessor, new BlockSelection() { Position = pos, Block = block });

            // Shouldn't be null since we are passing in the block and position, but just in case
            if (multiblockOrigin == null || multiblockOrigin.Position == null)
            {
                return false;
            }
            var testBlock = multiblockOrigin.Block ?? block;

            var blockEntity = BlockAccessor.GetBlockEntity(multiblockOrigin.Position);

            if (testBlock.HasBehavior<BlockBehaviorDoor>())
            {
                if (blockEntity == null) return false;
                return blockEntity.GetBehavior<BEBehaviorDoor>()?.Opened == true;
            }

            if (testBlock.HasBehavior<BlockBehaviorTrapDoor>())
            {
                if (blockEntity == null) return false;
                return blockEntity.GetBehavior<BEBehaviorTrapDoor>()?.Opened == true;
            }                

            // Check if the block is gas, liquid, or rain permeable with the assumption that rain permeable blocks are non-solid and the player can access beyond them;
            return IsGasOrLiquid(testBlock) || testBlock.RainPermeable;
        }

        /// <summary>
        /// Check if a block is gas or liquid.
        /// </summary>
        /// <param name="block"></param>
        /// <returns></returns>
        private static int ComparePlacementDistance(BlockPos a, BlockPos b, BlockPos centrePos)
        {
            int dy = (a.Y - centrePos.Y).CompareTo(b.Y - centrePos.Y);
            if (dy != 0) return dy;
            return centrePos.DistanceTo(a).CompareTo(centrePos.DistanceTo(b));
        }

        private bool IsGasOrLiquid(Block block)
        {
            return block.MatterState is EnumMatterState.Liquid or EnumMatterState.Gas;
        }

        /// <summary>
        /// Get the neighboring block positions around a given block position and return in a random order.
        /// </summary>
        private IEnumerable<BlockPos> GetNeighbors(BlockPos blockPos, bool onlyHorizontal = false)
        {
            var neighbors = new List<BlockPos>
            {
                blockPos.NorthCopy(),
                blockPos.SouthCopy(),
                blockPos.EastCopy(),
                blockPos.WestCopy()
            };
            if (!onlyHorizontal)
            {
                neighbors.Add(blockPos.UpCopy());
                neighbors.Add(blockPos.DownCopy());
            }

            for (int i = neighbors.Count - 1; i > 0; i--)
            {
                int j = Rand.Next(i + 1);
                (neighbors[j], neighbors[i]) = (neighbors[i], neighbors[j]);
            }

            foreach (var neighbor in neighbors)
                yield return neighbor;
        }

        public List<(Block block, BlockFacing facing)> GetBlockFacings(Block block)
        {
            var directions = new[] { BlockFacing.NORTH, BlockFacing.EAST, BlockFacing.SOUTH, BlockFacing.WEST };
            var blocks = new List<(Block, BlockFacing)>();

            foreach (var facing in directions)
            {
                var assetLocation = block.Code.Clone();
                var baseCode = assetLocation.FirstCodePart();
                assetLocation.Path = $"{baseCode}-{facing.Code}";

                var blockFound = Api.World.GetBlock(assetLocation);
                if (blockFound != null)
                {
                    blocks.Add((blockFound, facing));
                }
            }

            // Randomize the list using Fisher-Yates shuffle
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                int j = Rand.Next(i + 1);
                (blocks[j], blocks[i]) = (blocks[i], blocks[j]);
            }

            return blocks;
        }


        public BlockSelection? CheckCanPlaceBlock(Block droppedBlock, BlockPos position)
        {
            var testBlock = BlockAccessor.GetBlock(position);
            if (!testBlock.IsReplacableBy(droppedBlock)) return null;

            // Check support for main position - for multiblocks this will be the controller.
            if (!HasSupport(droppedBlock, position))
            {
                return null;
            }

            bool isMultiblock = droppedBlock.GetBehavior<BlockBehaviorMultiblock>() != null;

            if (isMultiblock)
            {
                var blockFacings = GetBlockFacings(droppedBlock);

                foreach (var item in blockFacings)
                {
                    var testSelection = new BlockSelection()
                    {
                        Position = position.Copy(),
                        Face = item.facing,
                        HitPosition = new Vec3d(0.5, 0.5, 0.5), // Center hit position
                    };

                    var failureCode = string.Empty;

                    var multiblockBehavior = item.block.GetBehavior<BlockBehaviorMultiblock>();
                    if (multiblockBehavior == null)
                    {
                        continue;
                    }

                    EnumHandling handling = EnumHandling.PreventDefault;
                    if (!multiblockBehavior.CanPlaceBlock(Api.World, null, testSelection, ref handling, ref failureCode))
                    {
                        continue;
                    }

                    return testSelection;                      
                }

                return null;
            }
            else
            {
                return new BlockSelection
                {
                    Position = position,
                    Face = GetRandomFacing(),
                    HitPosition = new Vec3d(0.5, 0.5, 0.5), // Center hit position
                };
            }
        }

        private bool HasSupport(Block droppedBlock, BlockPos pos)
        {
            var targetBlock = BlockAccessor.GetBlock(pos);
            var isUnstableFalling = CarriesUnstableFalling(droppedBlock);

            if (targetBlock.MatterState is EnumMatterState.Liquid)
            {
                // A liquid target cannot hold a block the vanilla game will sink:
                // unstable-falling blocks (vessels, flowerpots, planters, loot
                // vessels) placed into liquid slide to the bottom, far from where
                // they were dropped. Refuse the placement so the drop search keeps
                // looking for the nearest solid support (the shore or pool rim)
                // and, when none is reachable, falls back to the entity near the
                // player. Every other block keeps the liquid-as-support behavior
                // (the chest drop rows pin it).
                return !isUnstableFalling;
            }

            // The target-cell check above misses a seabed target that is not
            // itself liquid (seagrass and other water plants are passable and
            // replaceable). Placing an unstable block there still leaves it at
            // the bottom of the water column, so treat a submerged target the
            // same way.
            if (isUnstableFalling && IsUnderLiquidSurface(pos))
            {
                return false;
            }

            var below = pos.DownCopy();
            var blockBelow = BlockAccessor.GetBlock(below);
            if (blockBelow == null || blockBelow.IsReplacableBy(droppedBlock) || IsGasOrLiquid(blockBelow))
            {
                Api.Logger.Debug("No support below {0} - The block is {1}", pos, blockBelow?.Code);
                return false;
            }
            return true;
        }

        /// <summary>
        /// True when a liquid cell sits above <paramref name="pos"/> before open
        /// air or solid cover - i.e. the target is below a water surface.
        /// Walking up through passable water plants catches a seabed target
        /// (seagrass) that the target-cell liquid check alone misses.
        /// </summary>
        private bool IsUnderLiquidSurface(BlockPos pos)
        {
            for (var above = pos.UpCopy(); BlockAccessor.IsValidPos(above); above = above.UpCopy())
            {
                var block = BlockAccessor.GetBlock(above);
                if (block == null) return false;
                if (block.MatterState is EnumMatterState.Liquid) return true;
                if (block.MatterState is EnumMatterState.Gas) return false;
                if (!IsPassable(block, above)) return false;
            }
            return false;
        }

        /// <summary>
        /// True when the block carries the vanilla unstable-falling behavior.
        /// Matched by behavior type name rather than a compile-time content
        /// reference: the behavior ships in the game's bundled content
        /// assembly, and a name match also catches modded blocks that mount
        /// the same behavior.
        /// </summary>
        private static bool CarriesUnstableFalling(Block block)
        {
            var behaviors = block?.BlockBehaviors;
            if (behaviors == null) return false;
            foreach (var behavior in behaviors)
            {
                if (behavior == null) continue;
                var name = behavior.GetType().Name;
                if (name != null && name.IndexOf("UnstableFalling", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private BlockFacing GetRandomFacing()
        {
            // Get a random horizontal direction
            var directions = new[] { "north", "east", "south", "west" };
            var randomIndex = Rand.Next(directions.Length);
            return BlockFacing.FromCode(directions[randomIndex]);
        }

    }
}
