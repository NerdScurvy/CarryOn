
using System;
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
            if (!GameVersion.IsAtLeastVersion(GameVersion.OverallVersion, "1.23.0-pre.0"))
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
    }
}