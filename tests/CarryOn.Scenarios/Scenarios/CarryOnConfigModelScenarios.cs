using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using CarryOn.API.Common.Models;
using CarryOn.Common.Models;
using Vintagestory.API.Common;
using Xunit;
using static CarryOn.Common.Models.CarryCodes;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Plain model-level tests for <see cref="CarryOnConfig"/> behavior that is
    /// deterministic and does not require an Atlas/server boot.
    /// </summary>
    [Trait("area", "Config")]
    [Trait("summary", "CarryOnConfig model behavior: slot-default backfilling, behavior-surface signature contract, backpack mapping/cache semantics, and backpack transform-group validation warnings.")]
    public class CarryOnConfigModelScenarios
    {
        static CarryOnConfigModelScenarios()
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

        private sealed class TestLogger : ILogger
        {
            public List<string> Warnings { get; } = [];

            public void Log(EnumLogType logType, string message) { }
            public void Log(EnumLogType logType, string format, params object[] args) { }
            public void LogException(EnumLogType logType, Exception ex) { }
            public void Notification(string message) { }
            public void Notification(string format, params object[] args) { }
            public void Warning(string message) => Warnings.Add(message);
            public void Warning(string format, params object[] args) => Warnings.Add(args is { Length: > 0 } ? string.Format(format, args) : format);
            public void Warning(Exception e) => Warnings.Add(e.ToString());
            public void Error(string message) { }
            public void Error(string format, params object[] args) { }
            public void Error(Exception e) { }
            public void Debug(string message) { }
            public void Debug(string format, params object[] args) { }
            public void VerboseDebug(string message) { }
            public void VerboseDebug(string format, params object[] args) { }
            public void Event(string message) { }
            public void Event(string format, params object[] args) { }
            public void Audit(string message) { }
            public void Audit(string format, params object[] args) { }
            public void StoryEvent(string message) { }
            public void StoryEvent(string format, params object[] args) { }
            public void Build(string message) { }
            public void Build(string format, params object[] args) { }
            public void Chat(string message) { }
            public void Chat(string format, params object[] args) { }
            public void Fatal(string message) { }
            public void Fatal(string format, params object[] args) { }
            public void Fatal(Exception e) { }
            public void Worldgen(string message) { }
            public void Worldgen(string format, params object[] args) { }
            public bool TraceLog { get; set; }
            public void ClearWatchers() { }
            public event LogEntryDelegate? EntryAdded { add { } remove { } }
        }

        /// <summary>
        /// EnsureSlotDefaults fills only missing walk-speed and hunger-rate slot defaults and
        /// preserves explicitly provided values.
        /// </summary>
        [Trait("summary", "EnsureSlotDefaults backfills missing slot defaults for walk speed and hunger rate without overwriting provided values.")]
        [Trait("pins", "Explicit slot overrides survive default backfilling.")]
        [Trait("role", "regression")]
        [Fact]
        public void EnsureSlotDefaults_FillsMissingSlots_WithoutOverwritingProvidedValues()
        {
            var config = new CarryOnConfig();
            config.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Hands = null;
            config.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Back = -0.9f;
            config.CarryHungerRate.ModifierOverrides.SlotDefaults.Hands = 0.7f;
            config.CarryHungerRate.ModifierOverrides.SlotDefaults.Back = null;

            config.EnsureSlotDefaults();

            Assert.Equal(Defaults.WalkSpeedModifier[CarrySlot.Hands], config.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Hands);
            Assert.Equal(-0.9f, config.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Back);
            Assert.Equal(0.7f, config.CarryHungerRate.ModifierOverrides.SlotDefaults.Hands);
            Assert.Equal(Defaults.HungerRateModifier[CarrySlot.Back], config.CarryHungerRate.ModifierOverrides.SlotDefaults.Back);
        }

        /// <summary>
        /// EnsureSlotDefaults tolerates missing modifier sections instead of throwing.
        /// </summary>
        [Trait("summary", "EnsureSlotDefaults is a no-op when modifier override sections are missing.")]
        [Trait("pins", "Slot-default backfilling must not require populated modifier sections.")]
        [Trait("role", "regression")]
        [Fact]
        public void EnsureSlotDefaults_IsSafe_WhenModifierSectionsAreMissing()
        {
            var config = new CarryOnConfig();
            config.CarryWalkSpeed.ModifierOverrides = null!;
            config.CarryHungerRate = null!;

            var ex = Record.Exception(() => config.EnsureSlotDefaults());

            Assert.Null(ex);
        }

        /// <summary>
        /// Behavior-surface edits that affect conditioning change the signature.
        /// </summary>
        [Trait("summary", "ComputeBehaviorSurfaceSignature changes for edits to carryables, interactables, filters, and behavior-surface carry options.")]
        [Trait("pins", "Behavior-relevant config edits invalidate the behavior-surface signature.")]
        [Trait("role", "regression")]
        [Fact]
        public void ComputeBehaviorSurfaceSignature_ChangesForBehaviorSurfaceEdits()
        {
            var baseline = new CarryOnConfig().ComputeBehaviorSurfaceSignature();

            var carryables = new CarryOnConfig();
            carryables.Carryables.Chest = !carryables.Carryables.Chest;
            Assert.NotEqual(baseline, carryables.ComputeBehaviorSurfaceSignature());

            var carryablesOnBack = new CarryOnConfig();
            carryablesOnBack.CarryablesOnBack.Barrel = !carryablesOnBack.CarryablesOnBack.Barrel;
            Assert.NotEqual(baseline, carryablesOnBack.ComputeBehaviorSurfaceSignature());

            var interactables = new CarryOnConfig();
            interactables.Interactables.Door = !interactables.Interactables.Door;
            Assert.NotEqual(baseline, interactables.ComputeBehaviorSurfaceSignature());

            var filters = new CarryOnConfig();
            filters.CarryablesFilters.AutoMapSimilar = !filters.CarryablesFilters.AutoMapSimilar;
            Assert.NotEqual(baseline, filters.ComputeBehaviorSurfaceSignature());

            var pickupGroundBag = new CarryOnConfig();
            pickupGroundBag.CarryOptions.PickupGroundStorageBagWhileCarrying = !pickupGroundBag.CarryOptions.PickupGroundStorageBagWhileCarrying;
            Assert.NotEqual(baseline, pickupGroundBag.ComputeBehaviorSurfaceSignature());

            var highCapacityBack = new CarryOnConfig();
            highCapacityBack.CarryOptions.AllowHighCapacityStorageOnBack = !highCapacityBack.CarryOptions.AllowHighCapacityStorageOnBack;
            Assert.NotEqual(baseline, highCapacityBack.ComputeBehaviorSurfaceSignature());
        }

        /// <summary>
        /// Non-behavior edits do not change the behavior-surface signature.
        /// </summary>
        [Trait("summary", "ComputeBehaviorSurfaceSignature ignores non-behavior edits such as speeds, debug flags, backpack mappings, and config version.")]
        [Trait("pins", "Non-behavior config edits do not invalidate the behavior-surface signature.")]
        [Trait("role", "regression")]
        [Fact]
        public void ComputeBehaviorSurfaceSignature_IgnoresNonBehaviorEdits()
        {
            var baseline = new CarryOnConfig().ComputeBehaviorSurfaceSignature();

            var speed = new CarryOnConfig();
            speed.CarryOptions.InteractSpeedMultiplier = 2.0f;
            speed.CarryWalkSpeed.HandsEnabled = !speed.CarryWalkSpeed.HandsEnabled;
            speed.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Hands = -0.9f;
            speed.CarryHungerRate.MinSaturationThreshold = 999f;
            Assert.Equal(baseline, speed.ComputeBehaviorSurfaceSignature());

            var options = new CarryOnConfig();
            options.CarryOptions.BackSlotEnabled = !options.CarryOptions.BackSlotEnabled;
            options.CarryOptions.TooHotToCarry = !options.CarryOptions.TooHotToCarry;
            options.CarryOptions.CarryAttachedWallSigns = !options.CarryOptions.CarryAttachedWallSigns;
            Assert.Equal(baseline, options.ComputeBehaviorSurfaceSignature());

            var debug = new CarryOnConfig();
            debug.DebuggingOptions.LoggingEnabled = !debug.DebuggingOptions.LoggingEnabled;
            debug.DebuggingOptions.ReconditionOnConfigChange = !debug.DebuggingOptions.ReconditionOnConfigChange;
            Assert.Equal(baseline, debug.ComputeBehaviorSurfaceSignature());

            var backpacks = new CarryOnConfig
            {
                BackpackTypes = new Dictionary<string, string[]>
                {
                    ["satchel"] = ["game:test-satchel"]
                }
            };
            backpacks.InvalidateBackpackCache();
            Assert.Equal(baseline, backpacks.ComputeBehaviorSurfaceSignature());

            var version = new CarryOnConfig { ConfigVersion = 999 };
            Assert.Equal(baseline, version.ComputeBehaviorSurfaceSignature());
        }

        /// <summary>
        /// BackpackMapping flattens type entries, rebuilds after invalidation, and keeps the
        /// first mapping for duplicate codes.
        /// </summary>
        [Trait("summary", "BackpackMapping flattens BackpackTypes, rebuilds after cache invalidation, and preserves first-mapping-wins for duplicate codes.")]
        [Trait("pins", "Backpack mapping cache reflects current BackpackTypes and duplicate-code precedence.")]
        [Trait("role", "regression")]
        [Fact]
        public void BackpackMapping_FlattensTypes_RebuildsAfterInvalidation_AndFirstMappingWins()
        {
            var config = new CarryOnConfig
            {
                BackpackTypes = new Dictionary<string, string[]>
                {
                    ["small"] = ["game:pack-a", "game:shared"],
                    ["large"] = ["game:pack-b", "game:shared"]
                }
            };

            Assert.Equal("small", config.BackpackMapping["game:pack-a"]);
            Assert.Equal("large", config.BackpackMapping["game:pack-b"]);
            Assert.Equal("small", config.BackpackMapping["game:shared"]);

            config.BackpackTypes["satchel"] = ["game:satchel"];
            config.BackpackTypes.Remove("small");
            config.InvalidateBackpackCache();

            Assert.False(config.BackpackMapping.ContainsKey("game:pack-a"));
            Assert.Equal("large", config.BackpackMapping["game:shared"]);
            Assert.Equal("satchel", config.BackpackMapping["game:satchel"]);
        }

        /// <summary>
        /// An explicitly empty BackpackTypes map produces an empty backpack mapping.
        /// </summary>
        [Trait("summary", "An explicitly empty BackpackTypes map yields an empty BackpackMapping.")]
        [Trait("pins", "Explicitly empty backpack configuration is preserved instead of falling back to defaults.")]
        [Trait("role", "regression")]
        [Fact]
        public void BackpackMapping_AllowsExplicitEmptyMapping()
        {
            var config = new CarryOnConfig
            {
                BackpackTypes = new Dictionary<string, string[]>()
            };
            config.InvalidateBackpackCache();

            Assert.NotNull(config.BackpackMapping);
            Assert.Empty(config.BackpackMapping);
        }

        /// <summary>
        /// Backpack transform-group validation warns only for unknown non-empty type names.
        /// </summary>
        [Trait("summary", "ValidateBackpackTransformGroups warns only for unknown non-empty BackpackTypes keys.")]
        [Trait("pins", "Known and blank backpack type entries do not produce transform-group warnings.")]
        [Trait("role", "regression")]
        [Fact]
        public void ValidateBackpackTransformGroups_WarnsOnlyForUnknownTypes()
        {
            var logger = new TestLogger();
            var config = new CarryOnConfig
            {
                BackpackTypes = new Dictionary<string, string[]>
                {
                    ["small"] = ["game:hunterbackpack"],
                    ["custom"] = ["game:custom-pack"],
                    [""] = ["game:ignored"]
                }
            };

            config.ValidateBackpackTransformGroups(logger);

            var warning = Assert.Single(logger.Warnings);
            Assert.Contains("custom", warning, StringComparison.Ordinal);
            Assert.DoesNotContain("small", warning, StringComparison.Ordinal);
        }

        /// <summary>
        /// Backpack transform-group validation is silent for known, empty, or null-safe inputs.
        /// </summary>
        [Trait("summary", "ValidateBackpackTransformGroups emits no warnings for known types, empty maps, or null logger/config cases.")]
        [Trait("pins", "Backpack transform-group validation is tolerant of known, empty, and null-safe inputs.")]
        [Trait("role", "regression")]
        [Fact]
        public void ValidateBackpackTransformGroups_NoWarning_ForKnownEmptyOrNullInputs()
        {
            var known = new CarryOnConfig
            {
                BackpackTypes = new Dictionary<string, string[]>
                {
                    ["small"] = ["game:hunterbackpack"],
                    ["large"] = ["game:backpack-normal"],
                    ["none"] = []
                }
            };
            var knownLogger = new TestLogger();
            known.ValidateBackpackTransformGroups(knownLogger);
            Assert.Empty(knownLogger.Warnings);

            var emptyLogger = new TestLogger();
            new CarryOnConfig { BackpackTypes = new Dictionary<string, string[]>() }.ValidateBackpackTransformGroups(emptyLogger);
            Assert.Empty(emptyLogger.Warnings);

            var ex = Record.Exception(() => new CarryOnConfig().ValidateBackpackTransformGroups(null!));
            Assert.Null(ex);
        }
    }
}
