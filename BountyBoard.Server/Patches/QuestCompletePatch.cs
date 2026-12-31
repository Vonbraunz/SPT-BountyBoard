using System.Reflection;
using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Quests;

namespace BountyBoard.Server.Patches;

// pays out after vanilla completed the task. Settle() re-checks the handover counter so a client that skips the hand-in gets nothing.
[Injectable]
public class QuestCompletePatch : AbstractPatch
{
    private static BountyService _bounty = null!;
    private static ISptLogger<QuestCompletePatch> _logger = null!;

    public QuestCompletePatch(BountyService bounty, ISptLogger<QuestCompletePatch> logger)
    {
        _bounty = bounty;
        _logger = logger;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(QuestController), nameof(QuestController.CompleteQuest));
    }

    [PatchPostfix]
    public static void Postfix(CompleteQuestRequestData request, MongoId sessionId)
    {
        try
        {
            if (request is null)
            {
                return;
            }

            _bounty.Settle(sessionId, request.QuestId);
        }
        catch (Exception ex)
        {
            _logger?.Warning($"[BountyBoard] quest complete patch failed: {ex.Message}");
        }
    }
}
