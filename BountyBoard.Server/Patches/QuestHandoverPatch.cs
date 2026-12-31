using System.Reflection;
using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Quests;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Utils;

namespace BountyBoard.Server.Patches;

// vanilla only checks the handed item's template against the condition, and easy and normal share the same dogtag tpl.
// the item id is what proves the tag came off the right contract's target.
[Injectable]
public class QuestHandoverPatch : AbstractPatch
{
    private static BountyService _bounty = null!;
    private static EventOutputHolder _outputs = null!;
    private static HttpResponseUtil _http = null!;
    private static ISptLogger<QuestHandoverPatch> _logger = null!;

    public QuestHandoverPatch(BountyService bounty, EventOutputHolder outputs, HttpResponseUtil http, ISptLogger<QuestHandoverPatch> logger)
    {
        _bounty = bounty;
        _outputs = outputs;
        _http = http;
        _logger = logger;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(QuestController), nameof(QuestController.HandoverQuest));
    }

    [PatchPrefix]
    public static bool Prefix(PmcData pmcData, HandoverQuestRequestData request, MongoId sessionID, ref ItemEventRouterResponse __result)
    {
        try
        {
            if (request is null)
            {
                return true;
            }

            var check = _bounty.ValidateHandover(sessionID, request.QuestId, request.ConditionId, request.Items);
            if (!check.Ours || check.Error is null)
            {
                return true;
            }

            _logger.Info($"[BountyBoard] rejected hand-in on {request.QuestId}: {check.Error}");

            var output = _outputs.GetOutput(sessionID);
            _http.AppendErrorToOutput(output, check.Error, BackendErrorCodes.QuestBadParam);
            __result = output;
            return false;
        }
        catch (Exception ex)
        {
            _logger?.Warning($"[BountyBoard] quest handover patch failed: {ex.Message}");
            return true;
        }
    }
}
