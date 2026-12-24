using System.IO;
using Vintagestory.API.Config;

namespace CarryOn.Utility
{
    /// <summary>
    /// Resolves paths under the game's data directory.
    /// </summary>
    /// <remarks>
    /// VS 1.23's ICoreAPI.GetOrCreateDataPath throws ArgumentException if the
    /// joined path contains ".." anywhere, including a relative --dataPath such
    /// as "..\VintageStoryData". Resolving against GamePaths.DataPath with
    /// Path.GetFullPath normalizes those segments and works on 1.22 and 1.23.
    /// </remarks>
    internal static class ModDataPaths
    {
        internal static string Resolve(string relativePath) =>
            Path.GetFullPath(Path.Combine(GamePaths.DataPath, relativePath));

        internal static string GetOrCreate(string relativePath)
        {
            var path = Resolve(relativePath);
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
