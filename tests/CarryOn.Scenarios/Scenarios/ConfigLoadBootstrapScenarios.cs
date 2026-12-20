using System;
using System.IO;
using System.Threading.Tasks;
using Atlas.Api;
using Atlas.XUnit;
using CarryOn.API.Common.Models;
using CarryOn.Common.Models;
using Newtonsoft.Json;
using Vintagestory.API.Config;
using Xunit;
using static CarryOn.Common.Models.CarryCodes;

namespace CarryOn.Scenarios
{
    /// <summary>
    /// Boot/load rows for server config bootstrap: a missing config file produces a valid
    /// default config at the current version and is persisted, while malformed or
    /// null-deserializing files recover to a valid current-version config without crashing boot.
    /// </summary>
    [Trait("area", "Config load")]
    [Trait("summary", "Server config bootstrap rows: missing, malformed, and null config files recover to a valid current-version CarryOnConfig at load time.")]
    [AtlasDataFiles("fixtures/LoadMissingConfig", TargetPath = "ModConfig")]
    public class ConfigLoadMissingConfigScenarios : CarryOnScenarioBase
    {
        private static string ConfigPath => Path.Combine(GamePaths.DataPath, "ModConfig", ConfigFile);

        /// <summary>
        /// When no config file exists at boot, server load creates a valid default config at the
        /// current version and persists it to disk.
        /// </summary>
        [Trait("summary", "A missing config file boots to current-version defaults and is written back to disk.")]
        [Trait("pins", "First-run/missing-file bootstrap yields a valid persisted CarryOnConfig at the current version.")]
        [Trait("role", "regression")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task MissingConfig_BootsToCurrentDefaults_AndPersists()
        {
            Assert.NotNull(Mod.Config);
            Assert.Equal(CarryCodes.CurrentConfigVersion, Mod.Config.ConfigVersion);

            var defaults = new CarryOnConfig(CarryCodes.CurrentConfigVersion);
            Assert.Equal(defaults.Carryables.Chest, Mod.Config.Carryables.Chest);
            Assert.Equal(defaults.CarryOptions.InteractSpeedMultiplier, Mod.Config.CarryOptions.InteractSpeedMultiplier);
            Assert.Equal(defaults.CarryOptions.BackSlotEnabled, Mod.Config.CarryOptions.BackSlotEnabled);
            Assert.NotNull(Mod.Config.CarryWalkSpeed?.ModifierOverrides?.SlotDefaults);
            Assert.NotNull(Mod.Config.CarryHungerRate?.ModifierOverrides?.SlotDefaults);

            Assert.True(File.Exists(ConfigPath), "Missing config must be persisted during bootstrap");
            var onDisk = JsonConvert.DeserializeObject<CarryOnConfig>(File.ReadAllText(ConfigPath));
            Assert.NotNull(onDisk);
            Assert.Equal(CarryCodes.CurrentConfigVersion, onDisk!.ConfigVersion);

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }
    }

    /// <summary>
    /// Boot/load recovery for malformed config JSON: server startup must not crash and must
    /// fall back to a valid current-version config.
    /// </summary>
    [Trait("area", "Config load")]
    [Trait("summary", "A malformed config file at boot falls back to a valid current-version CarryOnConfig without crashing server startup.")]
    [AtlasDataFiles("fixtures/LoadMalformedConfig", TargetPath = "ModConfig")]
    public class ConfigLoadMalformedConfigScenarios : CarryOnScenarioBase
    {
        /// <summary>
        /// Malformed JSON at boot is recovered to a valid current-version config.
        /// </summary>
        [Trait("summary", "Malformed config JSON recovers to current-version defaults at boot.")]
        [Trait("pins", "Unreadable/malformed config input does not prevent server bootstrap from producing a valid CarryOnConfig.")]
        [Trait("role", "regression")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task MalformedConfig_BootsToCurrentDefaults()
        {
            Assert.NotNull(Mod.Config);
            Assert.Equal(CarryCodes.CurrentConfigVersion, Mod.Config.ConfigVersion);

            var defaults = new CarryOnConfig(CarryCodes.CurrentConfigVersion);
            Assert.Equal(defaults.Carryables.Chest, Mod.Config.Carryables.Chest);
            Assert.Equal(defaults.CarryOptions.InteractSpeedMultiplier, Mod.Config.CarryOptions.InteractSpeedMultiplier);

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }
    }

    /// <summary>
    /// Boot/load recovery for a config file that deserializes to null: server startup must not
    /// crash and must produce a valid current-version config.
    /// </summary>
    [Trait("area", "Config load")]
    [Trait("summary", "A null-deserializing config file at boot is treated as missing and recovers to a valid current-version CarryOnConfig.")]
    [AtlasDataFiles("fixtures/LoadNullConfig", TargetPath = "ModConfig")]
    public class ConfigLoadNullConfigScenarios : CarryOnScenarioBase
    {
        private static string ConfigPath => Path.Combine(GamePaths.DataPath, "ModConfig", ConfigFile);

        /// <summary>
        /// A config file containing JSON null is treated as missing/invalid content and bootstraps
        /// to persisted current-version defaults.
        /// </summary>
        [Trait("summary", "A null config payload boots to current-version defaults and is written back to disk.")]
        [Trait("pins", "Null deserialization recovery yields a valid persisted CarryOnConfig at the current version.")]
        [Trait("role", "regression")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task NullConfig_BootsToCurrentDefaults_AndPersists()
        {
            Assert.NotNull(Mod.Config);
            Assert.Equal(CarryCodes.CurrentConfigVersion, Mod.Config.ConfigVersion);

            var defaults = new CarryOnConfig(CarryCodes.CurrentConfigVersion);
            Assert.Equal(defaults.Carryables.Chest, Mod.Config.Carryables.Chest);
            Assert.Equal(defaults.CarryOptions.BackSlotEnabled, Mod.Config.CarryOptions.BackSlotEnabled);

            Assert.True(File.Exists(ConfigPath), "Recovered null config must be persisted during bootstrap");
            var onDisk = JsonConvert.DeserializeObject<CarryOnConfig>(File.ReadAllText(ConfigPath));
            Assert.NotNull(onDisk);
            Assert.Equal(CarryCodes.CurrentConfigVersion, onDisk!.ConfigVersion);

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }
    }

    /// <summary>
    /// Boot/load upgrade rows: server startup upgrades legacy/older config content, applies slot
    /// defaults, and persists the upgraded result.
    /// </summary>
    [Trait("area", "Config load")]
    [Trait("summary", "Server config bootstrap upgrades legacy config content, applies slot defaults, and persists the upgraded current-version config.")]
    [AtlasDataFiles("fixtures/LoadUpgradeConfig", TargetPath = "ModConfig")]
    public class ConfigLoadUpgradeScenarios : CarryOnScenarioBase
    {
        private static string ConfigPath => Path.Combine(GamePaths.DataPath, "ModConfig", ConfigFile);

        /// <summary>
        /// A v3 config seeded before boot is upgraded through the migration chain, has slot
        /// defaults ensured, and is written back at the current version.
        /// </summary>
        [Trait("summary", "A legacy v3 config upgrades to the current version at boot, applies slot defaults, and persists the upgraded file.")]
        [Trait("pins", "Server bootstrap applies UpgradeVersion and EnsureSlotDefaults and writes back the upgraded config.")]
        [Trait("role", "regression")]
        [AtlasScenario(RollbackWorld = true)]
        public async Task LegacyConfig_UpgradesEnsuresDefaults_AndPersists()
        {
            Assert.NotNull(Mod.Config);
            Assert.Equal(CarryCodes.CurrentConfigVersion, Mod.Config.ConfigVersion);

            // v3 -> v4 migration outcomes from seeded legacy keys
            Assert.False(Mod.Config.CarryWalkSpeed.HandsEnabled, "IgnoreCarrySpeedPenalty=true must disable hands speed penalty");
            Assert.False(Mod.Config.CarryWalkSpeed.BackEnabled, "IgnoreCarrySpeedPenalty=true must disable back speed penalty");
            var anvil = Mod.Config.CarryWalkSpeed.ModifierOverrides.ByBlockCode.Find(e => e.Key == "game:anvil");
            Assert.NotNull(anvil);
            Assert.Equal(-0.5f, anvil!.Hands);
            Assert.Null(anvil.Back);

            // EnsureSlotDefaults applied during load upgrade path
            Assert.Equal(-0.12f, Mod.Config.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Hands);
            Assert.Equal(Defaults.WalkSpeedModifier[CarrySlot.Back], Mod.Config.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Back);
            Assert.NotNull(Mod.Config.CarryHungerRate.ModifierOverrides.SlotDefaults.Hands);
            Assert.NotNull(Mod.Config.CarryHungerRate.ModifierOverrides.SlotDefaults.Back);

            Assert.True(File.Exists(ConfigPath), "Upgraded config must be persisted during bootstrap");
            var onDisk = JsonConvert.DeserializeObject<CarryOnConfig>(File.ReadAllText(ConfigPath));
            Assert.NotNull(onDisk);
            Assert.Equal(CarryCodes.CurrentConfigVersion, onDisk!.ConfigVersion);
            Assert.False(onDisk!.CarryWalkSpeed.HandsEnabled);
            Assert.False(onDisk.CarryWalkSpeed.BackEnabled);
            Assert.Equal(-0.12f, onDisk.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Hands);
            Assert.Equal(Defaults.WalkSpeedModifier[CarrySlot.Back], onDisk.CarryWalkSpeed.ModifierOverrides.SlotDefaults.Back);

            Assert.NotNull(World.Api);
            await Task.CompletedTask;
        }
    }
}
