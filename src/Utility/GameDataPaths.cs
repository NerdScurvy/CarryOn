using System.IO;
using Newtonsoft.Json;
using Vintagestory.API.Config;

namespace CarryOn.Utility
{
    /// <summary>
    /// Resolves paths under the game's data directory and reads/writes mod config
    /// files without the engine's ".."-rejecting path helpers.
    /// </summary>
    /// <remarks>
    /// VS 1.23's ICoreAPI.GetOrCreateDataPath, LoadModConfig, and StoreModConfig
    /// throw ArgumentException if the joined path contains ".." anywhere,
    /// including a relative --dataPath such as "../data" (e.g. AMP panel servers).
    /// Resolving against GamePaths.DataPath / GamePaths.ModConfig with
    /// Path.GetFullPath normalizes those segments and works on 1.22 and 1.23.
    /// </remarks>
    internal static class GameDataPaths
    {
        internal static string Resolve(string relativePath) =>
            Path.GetFullPath(Path.Combine(GamePaths.DataPath, relativePath));

        internal static string GetOrCreate(string relativePath)
        {
            var path = Resolve(relativePath);
            Directory.CreateDirectory(path);
            return path;
        }

        internal static string ResolveModConfig(string fileName) =>
            Path.GetFullPath(Path.Combine(GamePaths.ModConfig, fileName));

        internal static T? LoadModConfig<T>(string fileName)
        {
            var path = ResolveModConfig(fileName);
            return File.Exists(path)
                ? JsonConvert.DeserializeObject<T>(File.ReadAllText(path))
                : default;
        }

        internal static void StoreModConfig<T>(T config, string fileName)
        {
            var path = ResolveModConfig(fileName);
            GamePaths.EnsurePathExists(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonConvert.SerializeObject(config, Formatting.Indented));
        }
    }
}
