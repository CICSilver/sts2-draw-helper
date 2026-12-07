using HarmonyLib;
using MapDrawHelper.Core;
using MegaCrit.Sts2.Core.Modding;

namespace MapDrawHelper;

[ModInitializer(nameof(Initialize))]
public static class Plugin
{
    private static bool _initialized;

    public static HelperSettings Settings { get; private set; } = new();
    public static Harmony? HarmonyInstance { get; private set; }

    public static void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        Settings = HelperSettings.Load();
        HarmonyInstance = new Harmony("com.cicsilver.mapdrawhelper");
        HarmonyInstance.PatchAll(typeof(Plugin).Assembly);
    }
}
