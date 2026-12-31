using System.Reflection;
using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;

namespace BountyBoard.Server.Patches;

// client/quest/list is the task tab asking what exists. rotates finished cycles and makes sure the profile carries
// a started status for every open contract before the list is built.
[Injectable]
public class QuestListPatch : AbstractPatch
{
    private static BountyService _bounty = null!;
    private static ISptLogger<QuestListPatch> _logger = null!;

    public QuestListPatch(BountyService bounty, ISptLogger<QuestListPatch> logger)
    {
        _bounty = bounty;
        _logger = logger;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(QuestController), nameof(QuestController.GetClientQuests));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId)
    {
        try
        {
            _bounty.PrepareForQuestList(sessionId);
        }
        catch (Exception ex)
        {
            _logger?.Warning($"[BountyBoard] quest list patch failed: {ex.Message}");
        }
    }
}
