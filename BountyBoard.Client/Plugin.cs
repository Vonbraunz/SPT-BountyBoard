using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace BountyBoard.Client;

[BepInPlugin(Guid, "BountyBoard.Client", Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "com.vonbraunz.bountyboard.client";
    public const string Version = "3.0.0";

    public static Plugin Instance;

    public static ConfigEntry<KeyboardShortcut> ScanTargetKey;

    public override void Load()
    {
        Instance = this;

        ScanTargetKey = Config.Bind(
            "General",
            "Scan Target Key",
            new KeyboardShortcut(KeyCode.O),
            "Press in raid to ask palach's board who is still breathing in this raid."
        );

        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<BountyRaid>())
        {
            ClassInjector.RegisterTypeInIl2Cpp<BountyRaid>();
        }

        new RaidStartPatch().Enable();

        Log.LogInfo($"BountyBoard.Client v{Version} loaded.");
    }

    public static void Info(string message)
    {
        Instance?.Log?.LogInfo(message);
    }

    public static void Warn(string message)
    {
        Instance?.Log?.LogWarning(message);
    }

    public static void Error(string message)
    {
        Instance?.Log?.LogError(message);
    }
}
