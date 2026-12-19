
using System;
using System.Reflection;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace CarryOn.Common.Compatibility
{
    public sealed class SeraphAttachmentPointCompat : ModSystem
    {
        private const string OldPath =
            "/elements/0/children/0/children/0/children/1/children/0/children/0/attachmentpoints/-";

        private const string NewPath =
            "/elements/0/children/0/children/0/children/1/children/0/children/0/attachmentPoints/-";

        public override double ExecuteOrder() => 0.01; // JSON patch loader is 0.05

        public override void AssetsLoaded(ICoreAPI api)
        {
            if (!GameVersion.IsAtLeastVersion(RuntimeOverallVersion(), "1.23.0-pre.0"))
                return;

            foreach (IAsset asset in api.Assets.GetMany("patches/", "carryon"))
            {
                if (!asset.Location.Path.Equals("patches/animations.json", StringComparison.OrdinalIgnoreCase))
                    continue;

                string json = asset.ToText();
                if (!json.Contains(OldPath, StringComparison.Ordinal))
                    continue;

                asset.Data = Encoding.UTF8.GetBytes(
                    json.Replace(OldPath, NewPath, StringComparison.Ordinal)
                );

                api.Logger.Notification("Carry On: applied 1.23 attachmentPoints compatibility fix.");
            }
        }

        // GameVersion.OverallVersion is a const, so a direct reference bakes the
        // compile-time engine version into the mod: a mod built against the 1.22
        // floor still sees "1.22.7" when running on 1.23 and skips this fix.
        // Read the field from the engine assembly that is actually loaded.
        private static string RuntimeOverallVersion()
        {
            FieldInfo? field = typeof(GameVersion).GetField(
                nameof(GameVersion.OverallVersion),
                BindingFlags.Public | BindingFlags.Static
            );

            if (field != null)
            {
                object? value = field.IsLiteral
                    ? field.GetRawConstantValue()
                    : field.GetValue(null);

                if (value is string version)
                    return version;
            }

            // Static (non-const) fallback for engines that expose only the long
            // form: "v1.23.0-pre.4 (Unstable)" -> "1.23.0-pre.4".
            return GameVersion.LongGameVersion.TrimStart('v').Split(' ')[0];
        }
    }
}
