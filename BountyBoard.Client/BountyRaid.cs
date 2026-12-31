using BepInEx.Unity.IL2CPP.Configuration;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace BountyBoard.Client;

// sits on the gameworld for the length of a raid. polls the alive player list once a second instead of juggling
// il2cpp delegates for onpersonadd / onplayerdead, which are a pain to unhook cleanly when the raid tears down.
public class BountyRaid : MonoBehaviour
{
    public BountyRaid(IntPtr pointer)
        : base(pointer) { }

    private readonly HashSet<string> _targets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _gone = new(StringComparer.OrdinalIgnoreCase);

    private GameWorld _world;
    private bool _applied;
    private float _nextPoll;

    public static void Start(GameWorld world)
    {
        if (world == null)
        {
            return;
        }

        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<BountyRaid>())
        {
            ClassInjector.RegisterTypeInIl2Cpp<BountyRaid>();
        }

        var raid = world.gameObject.AddComponent<BountyRaid>();
        raid._world = world;

        // http has to run off the main thread. update() picks the names up on the next frame.
        _ = Task.Run(BountyApi.Fetch);

        Plugin.Info("bounty raid component attached.");
    }

    private void Update()
    {
        if (!_applied)
        {
            var latest = BountyApi.Latest;
            if (latest != null)
            {
                _targets.Clear();
                foreach (var name in latest)
                {
                    _targets.Add(name);
                }

                _applied = true;
                Plugin.Info(_targets.Count == 0
                    ? "no open contracts this raid."
                    : $"tracking {_targets.Count} contract(s): {string.Join(", ", _targets)}");
            }
        }

        if (Plugin.ScanTargetKey != null && ShortcutDown(Plugin.ScanTargetKey.Value))
        {
            Scan();
        }

        if (Time.time < _nextPoll)
        {
            return;
        }

        _nextPoll = Time.time + 1f;
        Poll();
    }

    private void Poll()
    {
        if (_targets.Count == 0 || _world == null)
        {
            return;
        }

        var alive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var list = _world.AllAlivePlayersList;
            if (list != null)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    var player = list[i];
                    if (player == null || player.IsYourPlayer)
                    {
                        continue;
                    }

                    var name = Nickname(player);
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    alive.Add(name);

                    if (_targets.Contains(name) && _seen.Add(name))
                    {
                        Plugin.Info($"bounty target spotted: {name}");
                        Toast.Show($"BOUNTY TARGET SPOTTED\n{name} is in this raid. Bring the dogtag to palach.", true);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Warn("poll blew up: " + ex.Message);
            return;
        }

        foreach (var name in _seen)
        {
            if (alive.Contains(name) || !_gone.Add(name))
            {
                continue;
            }

            Plugin.Info($"bounty target down: {name}");
            Toast.Show($"BOUNTY COLLECTED\n{name} is dead. The dogtag is what palach pays for.", false);
        }
    }

    private void Scan()
    {
        if (_targets.Count == 0)
        {
            Toast.Show("Palach's board is empty. Nothing to scan for.", false);
            return;
        }

        var found = new List<string>();

        try
        {
            var list = _world?.AllAlivePlayersList;
            if (list != null)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    var player = list[i];
                    if (player == null || player.IsYourPlayer)
                    {
                        continue;
                    }

                    var name = Nickname(player);
                    if (!string.IsNullOrEmpty(name) && _targets.Contains(name) && !_gone.Contains(name))
                    {
                        found.Add(name);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Warn("scan blew up: " + ex.Message);
        }

        Toast.Show(
            found.Count > 0
                ? $"TARGETS IN RAID\n{string.Join(", ", found)}"
                : $"No targets on the board are alive in this raid.\nOpen contracts: {string.Join(", ", _targets)}",
            found.Count > 0
        );
    }

    // manual check instead of KeyboardShortcut.IsDown, which refuses to fire while any other key is held.
    private static bool ShortcutDown(KeyboardShortcut keys)
    {
        if (keys.MainKey == KeyCode.None || !Input.GetKeyDown(keys.MainKey))
        {
            return false;
        }

        foreach (var modifier in keys.Modifiers)
        {
            if (!Input.GetKey(modifier))
            {
                return false;
            }
        }

        return true;
    }

    private static string Nickname(Player player)
    {
        try
        {
            return player.Profile?.Info?.Nickname;
        }
        catch
        {
            return null;
        }
    }
}

internal static class Toast
{
    public static void Show(string text, bool alert)
    {
        try
        {
            EFT.Communications.NotificationManager.DisplayMessageNotification(
                text,
                EFT.Communications.ENotificationDurationType.Long,
                alert ? EFT.Communications.ENotificationIconType.Alert : EFT.Communications.ENotificationIconType.Default,
                default,
                true
            );
        }
        catch (Exception ex)
        {
            Plugin.Warn("toast failed: " + ex.Message);
        }
    }
}
