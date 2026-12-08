using System;
using System.Runtime.CompilerServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace RiverFeatures
{
    /// <summary>
    /// Client side: adds a River Features page to ConfigLib's settings window when the configlib mod is enabled. ConfigLib is
    /// optional. Without it this system does nothing, and the config files and /riverfeatures work exactly as before. No
    /// ConfigLib type appears in this class: they are all in ConfigLibBridge, which the runtime only loads when Register runs.
    /// </summary>
    public class ConfigLibSystem : ModSystem
    {
        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            try
            {
                if (!api.ModLoader.IsModEnabled("configlib")) return;
                if (!Register(api))
                    api.Logger.Notification("[RiverFeatures] {0}", "ConfigLib is installed, but this build of River Features has no ConfigLib page; edit the config files or use /riverfeatures.");
            }
            catch (Exception e)
            {
                // A ConfigLib version with a different API must never break the game: the files and commands still work.
                try { api.Logger.Warning("[RiverFeatures] {0}", "could not add the ConfigLib settings page (" + e.GetType().Name + ": " + e.Message + "); edit the config files or use /riverfeatures instead."); } catch (Exception) { }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool Register(ICoreClientAPI api) => ConfigLibBridge.Register(api);
    }
}
