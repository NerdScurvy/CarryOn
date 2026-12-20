using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using CarryOn.API.Common.Models;
using CarryOn.Common.Models;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;
using static CarryOn.Common.Models.CarryCodes;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Plain model-level tests for CarryOnConfig world-config tree serialization.
    /// Deterministic and does not require an Atlas/server boot.
    /// </summary>
    [Trait("area", "Config")]
    [Trait("summary", "CarryOnConfig tree serializer round-trips: nested modifier overrides/multipliers, carryable report settings, section defaults, and backpack type semantics.")]
    public class CarryOnConfigTreeSerializerScenarios
    {
        static CarryOnConfigTreeSerializerScenarios()
        {
            EnsureCarryOnAssemblyLoaded();
        }

        private static void EnsureCarryOnAssemblyLoaded()
        {
            const string carryOnAssemblyName = "CarryOn";
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (string.Equals(assembly.GetName().Name, carryOnAssemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            var netDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            string? configuration = netDir.Parent?.Name;
            if (configuration == null) return;

            string modDll = Path.GetFullPath(Path.Combine(
                netDir.FullName, "..", "..", "..", "..", "..", "bin", configuration, "net10.0", "CarryOn.dll"));
            if (!File.Exists(modDll)) return;

            string libDir = Path.GetFullPath(Path.Combine(
                netDir.FullName, "..", "..", "..", "..", "..", "..",
                "CarryOnLib", "bin", configuration, "net10.0"));

            string[] probeDirs = { AppContext.BaseDirectory, Path.GetDirectoryName(modDll)!, libDir };
            AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
                foreach (string dir in probeDirs)
                {
                    string candidate = Path.Combine(dir, name.Name + ".dll");
                    if (File.Exists(candidate)) return context.LoadFromAssemblyPath(candidate);
                }
                return null;
            };

            Assembly.LoadFrom(modDll);
        }

        /// <summary>
        /// Nested carry modifier overrides and multipliers round-trip through the tree
        /// serializer and missing slot defaults are backfilled on read.
        /// </summary>
        [Trait("summary", "CarryWalkSpeed and CarryHungerRate nested overrides and multipliers round-trip through the config tree with slot-default backfilling on read.")]
        [Trait("pins", "Tree serialization preserves nested modifier overrides/multipliers, skips whitespace-key entries, and applies slot defaults when reading.")]
        [Trait("role", "regression")]
        [Fact]
        public void CarryModifiers_RoundTrip_NestedOverridesMultipliers_AndApplySlotDefaults()
        {
            var config = new CarryOnConfig();

            config.CarryWalkSpeed.HandsEnabled = false;
            config.CarryWalkSpeed.BackAllowSprint = false;
            config.CarryWalkSpeed.ModifierOverrides.SlotDefaults = new SlotValueConfig { Hands = null, Back = -0.2f };
            config.CarryWalkSpeed.ModifierOverrides.ByBlockCode = new List<SlotModifierConfig>
            {
                new() { Key = " game:chest-* ", Hands = -0.5f, Back = null },
                new() { Key = "game:anvil", Hands = null, Back = -0.3f },
                new() { Key = "   ", Hands = -1f, Back = -1f }, // skipped on write (whitespace key)
                new() { Key = "no-slots", Hands = null, Back = null } // key present -> written and read back with null slots
            };
            config.CarryWalkSpeed.ModifierOverrides.ByBlockClass = new List<SlotModifierConfig>
            {
                new() { Key = "BlockChest", Hands = -0.1f, Back = -0.2f }
            };
            config.CarryWalkSpeed.Multipliers = new ModifierMultipliersConfig
            {
                Global = new SlotValueConfig { Hands = 1.1f, Back = 0.9f },
                ByBlockMaterial = new List<SlotMaterialMultiplierConfig>
                {
                    new() { Material = EnumBlockMaterial.Wood, Hands = 0.8f, Back = 0.7f },
                    new() { Material = EnumBlockMaterial.Stone, Hands = 1.2f, Back = null }
                }
            };

            config.CarryHungerRate.HandsEnabled = true;
            config.CarryHungerRate.MinSaturationThreshold = 42f;
            config.CarryHungerRate.ModifierOverrides.SlotDefaults = new SlotValueConfig { Hands = 0.25f, Back = null };
            config.CarryHungerRate.ModifierOverrides.ByBlockCode = new List<SlotModifierConfig>
            {
                new() { Key = "game:crate", Hands = 0.9f, Back = 0.4f }
            };
            config.CarryHungerRate.Multipliers = new ModifierMultipliersConfig
            {
                Global = new SlotValueConfig { Hands = 1.0f, Back = 1.3f },
                ByBlockMaterial = new List<SlotMaterialMultiplierConfig>
                {
                    new() { Material = EnumBlockMaterial.Metal, Hands = null, Back = 0.5f }
                }
            };

            var round = CarryOnConfig.FromTreeAttribute(config.ToTreeAttribute());

            Assert.False(round.CarryWalkSpeed.HandsEnabled);
            Assert.False(round.CarryWalkSpeed.BackAllowSprint);
            Assert.Equal(Defaults.WalkSpeedModifier[CarrySlot.Hands], round.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Hands); // filled by EnsureSlotDefaults
            Assert.Equal(-0.2f, round.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Back);

            var walkByCode = round.CarryWalkSpeed.ModifierOverrides.ByBlockCode;
            Assert.Equal(3, walkByCode.Count);
            var chest = Assert.Single(walkByCode, e => e.Key == "game:chest-*");
            Assert.Equal(-0.5f, chest.Hands);
            Assert.Null(chest.Back);
            var anvil = Assert.Single(walkByCode, e => e.Key == "game:anvil");
            Assert.Null(anvil.Hands);
            Assert.Equal(-0.3f, anvil.Back);
            var noSlots = Assert.Single(walkByCode, e => e.Key == "no-slots");
            Assert.Null(noSlots.Hands);
            Assert.Null(noSlots.Back);

            var walkByClass = Assert.Single(round.CarryWalkSpeed.ModifierOverrides.ByBlockClass);
            Assert.Equal("BlockChest", walkByClass.Key);
            Assert.Equal(-0.1f, walkByClass.Hands);
            Assert.Equal(-0.2f, walkByClass.Back);

            Assert.NotNull(round.CarryWalkSpeed.Multipliers);
            Assert.Equal(1.1f, round.CarryWalkSpeed.Multipliers!.Global.Hands);
            Assert.Equal(0.9f, round.CarryWalkSpeed.Multipliers.Global.Back);
            Assert.Equal(2, round.CarryWalkSpeed.Multipliers.ByBlockMaterial.Count);
            var wood = Assert.Single(round.CarryWalkSpeed.Multipliers.ByBlockMaterial, m => m.Material == EnumBlockMaterial.Wood);
            Assert.Equal(0.8f, wood.Hands);
            Assert.Equal(0.7f, wood.Back);
            var stone = Assert.Single(round.CarryWalkSpeed.Multipliers.ByBlockMaterial, m => m.Material == EnumBlockMaterial.Stone);
            Assert.Equal(1.2f, stone.Hands);
            Assert.Null(stone.Back);

            Assert.True(round.CarryHungerRate.HandsEnabled);
            Assert.Equal(42f, round.CarryHungerRate.MinSaturationThreshold);
            Assert.Equal(0.25f, round.CarryHungerRate.ModifierOverrides.SlotDefaults.Hands);
            Assert.Equal(Defaults.HungerRateModifier[CarrySlot.Back], round.CarryHungerRate.ModifierOverrides.SlotDefaults.Back); // filled
            var hungerCode = Assert.Single(round.CarryHungerRate.ModifierOverrides.ByBlockCode);
            Assert.Equal("game:crate", hungerCode.Key);
            Assert.Equal(0.9f, hungerCode.Hands);
            Assert.Equal(0.4f, hungerCode.Back);
            Assert.NotNull(round.CarryHungerRate.Multipliers);
            var metal = Assert.Single(round.CarryHungerRate.Multipliers!.ByBlockMaterial);
            Assert.Equal(EnumBlockMaterial.Metal, metal.Material);
            Assert.Null(metal.Hands);
            Assert.Equal(0.5f, metal.Back);
        }

        /// <summary>
        /// Carryable report settings round-trip, while invalid enum strings and missing fields
        /// fall back to safe defaults and an absent node keeps defaults.
        /// </summary>
        [Trait("summary", "CarryableReport settings round-trip through the config tree and invalid or missing report fields fall back to defaults.")]
        [Trait("pins", "Tree serialization preserves carryable report settings and tolerates invalid enum strings, missing fields, and absent report nodes.")]
        [Trait("role", "regression")]
        [Fact]
        public void CarryableReport_RoundTripsValues_AndInvalidEnumsOrMissingFieldsKeepDefaults()
        {
            var config = new CarryOnConfig();
            config.DebuggingOptions.LoggingEnabled = true;
            config.DebuggingOptions.DisableConfigWatcher = true;
            config.DebuggingOptions.CarryableReport = new CarryableReportConfig
            {
                Enabled = true,
                OutputToLog = false,
                FileFormat = ReportFileFormat.Html,
                ReportMode = ReportMode.CondensedAll,
                BlockFilters = ["game:*chest*", "mymod:*"]
            };

            var round = CarryOnConfig.FromTreeAttribute(config.ToTreeAttribute());
            Assert.True(round.DebuggingOptions.LoggingEnabled);
            Assert.True(round.DebuggingOptions.DisableConfigWatcher);
            Assert.True(round.DebuggingOptions.CarryableReport.Enabled);
            Assert.False(round.DebuggingOptions.CarryableReport.OutputToLog);
            Assert.Equal(ReportFileFormat.Html, round.DebuggingOptions.CarryableReport.FileFormat);
            Assert.Equal(ReportMode.CondensedAll, round.DebuggingOptions.CarryableReport.ReportMode);
            Assert.Equal(new[] { "game:*chest*", "mymod:*" }, round.DebuggingOptions.CarryableReport.BlockFilters);

            // Manual tree: invalid enum strings and missing fields preserve existing/default values
            var baseTree = (TreeAttribute)config.ToTreeAttribute();
            if (baseTree["DebuggingOptions"] is TreeAttribute dbg && dbg["CarryableReport"] is TreeAttribute report)
            {
                report.RemoveAttribute("BlockFilters");
                report.SetString("FileFormat", "NotAFormat");
                report.SetString("ReportMode", "NotAMode");
                report.RemoveAttribute("OutputToLog");
            }

            var fromManual = CarryOnConfig.FromTreeAttribute(baseTree);
            Assert.True(fromManual.DebuggingOptions.CarryableReport.Enabled); // preserved from serialized value
            Assert.True(fromManual.DebuggingOptions.CarryableReport.OutputToLog); // missing -> default
            Assert.Equal(new string[0], fromManual.DebuggingOptions.CarryableReport.BlockFilters); // missing -> default/empty
            Assert.Equal(ReportFileFormat.Markdown, fromManual.DebuggingOptions.CarryableReport.FileFormat); // invalid -> default
            Assert.Equal(ReportMode.Full, fromManual.DebuggingOptions.CarryableReport.ReportMode); // invalid -> default

            // Absent CarryableReport node leaves defaults
            var noReport = (TreeAttribute)new CarryOnConfig().ToTreeAttribute();
            if (noReport["DebuggingOptions"] is TreeAttribute dbg2)
            {
                dbg2.RemoveAttribute("CarryableReport");
            }
            var roundNoReport = CarryOnConfig.FromTreeAttribute(noReport);
            Assert.False(roundNoReport.DebuggingOptions.CarryableReport.Enabled);
            Assert.True(roundNoReport.DebuggingOptions.CarryableReport.OutputToLog);
            Assert.Equal(ReportFileFormat.Markdown, roundNoReport.DebuggingOptions.CarryableReport.FileFormat);
            Assert.Equal(ReportMode.Full, roundNoReport.DebuggingOptions.CarryableReport.ReportMode);
        }

        /// <summary>
        /// Representative root config sections round-trip, and absent sections in a minimal
        /// tree keep model defaults.
        /// </summary>
        [Trait("summary", "Representative root config sections round-trip through the config tree and absent sections keep defaults.")]
        [Trait("pins", "Tree serialization round-trips key root sections and does not require every section to be present when reading.")]
        [Trait("role", "regression")]
        [Fact]
        public void RootSections_RoundTrip_AndAbsentSectionsKeepDefaults()
        {
            var config = new CarryOnConfig
            {
                ConfigVersion = CurrentConfigVersion
            };
            config.Carryables.Chest = false;
            config.CarryablesOnBack.Crate = true;
            config.Interactables.Door = false;
            config.CarryablesFilters.AutoMapSimilar = false;
            config.CarryOptions.BackpackSelectionMode = BackpackSelectionMode.None;
            config.CarryOptions.InteractSpeedMultiplier = 1.5f;
            config.DropCarriedOnDamage.HandsEnabled = false;
            config.DropCarriedOnDamage.DropRange = 5;
            config.CarriedBlockEntity.Scale = 0.75f;
            config.CarriedBlockEntity.RandomDropRotation = false;

            var round = CarryOnConfig.FromTreeAttribute(config.ToTreeAttribute());
            Assert.Equal(CurrentConfigVersion, round.ConfigVersion);
            Assert.False(round.Carryables.Chest);
            Assert.True(round.CarryablesOnBack.Crate);
            Assert.False(round.Interactables.Door);
            Assert.False(round.CarryablesFilters.AutoMapSimilar);
            Assert.Equal(BackpackSelectionMode.None, round.CarryOptions.BackpackSelectionMode);
            Assert.Equal(1.5f, round.CarryOptions.InteractSpeedMultiplier);
            Assert.False(round.DropCarriedOnDamage.HandsEnabled);
            Assert.Equal(5, round.DropCarriedOnDamage.DropRange);
            Assert.Equal(0.75f, round.CarriedBlockEntity.Scale);
            Assert.False(round.CarriedBlockEntity.RandomDropRotation);

            // Absent sections keep defaults (tree with only version)
            var minimal = new TreeAttribute();
            minimal.SetInt("ConfigVersion", CurrentConfigVersion);
            var defaults = new CarryOnConfig();
            var fromMinimal = CarryOnConfig.FromTreeAttribute(minimal);

            Assert.Equal(defaults.Carryables.Chest, fromMinimal.Carryables.Chest);
            Assert.Equal(defaults.CarryablesOnBack.Barrel, fromMinimal.CarryablesOnBack.Barrel);
            Assert.Equal(defaults.Interactables.Door, fromMinimal.Interactables.Door);
            Assert.Equal(defaults.CarryOptions.BackpackSelectionMode, fromMinimal.CarryOptions.BackpackSelectionMode);
            Assert.Equal(defaults.DropCarriedOnDamage.HandsEnabled, fromMinimal.DropCarriedOnDamage.HandsEnabled);
            Assert.Equal(defaults.DropCarriedOnDamage.DropRange, fromMinimal.DropCarriedOnDamage.DropRange);
            Assert.Equal(defaults.CarriedBlockEntity.Scale, fromMinimal.CarriedBlockEntity.Scale);
            Assert.Equal(defaults.DebuggingOptions.LoggingEnabled, fromMinimal.DebuggingOptions.LoggingEnabled);
        }

        /// <summary>
        /// An absent BackpackTypes key keeps default mappings, while a present empty section
        /// is preserved as explicitly empty.
        /// </summary>
        [Trait("summary", "BackpackTypes absence keeps defaults but a present empty section round-trips as explicitly empty.")]
        [Trait("pins", "Tree serialization distinguishes absent BackpackTypes from an explicit empty BackpackTypes section.")]
        [Trait("role", "regression")]
        [Fact]
        public void BackpackTypes_KeyAbsentKeepsDefault_PresentEmptyIsPreserved()
        {
            // Absent key keeps property-initializer defaults
            var tree = (TreeAttribute)new CarryOnConfig().ToTreeAttribute();
            tree.RemoveAttribute("BackpackTypes");
            var absent = CarryOnConfig.FromTreeAttribute(tree);
            Assert.Equal("small", absent.BackpackMapping["game:hunterbackpack"]);
            Assert.Equal("large", absent.BackpackMapping["game:backpack-normal"]);

            // Present empty section is preserved as explicitly empty
            var config = new CarryOnConfig { BackpackTypes = new Dictionary<string, string[]>() };
            config.InvalidateBackpackCache();
            var round = CarryOnConfig.FromTreeAttribute(config.ToTreeAttribute());
            Assert.NotNull(round.BackpackTypes);
            Assert.Empty(round.BackpackTypes);
            Assert.Empty(round.BackpackMapping);
        }
    }
}
