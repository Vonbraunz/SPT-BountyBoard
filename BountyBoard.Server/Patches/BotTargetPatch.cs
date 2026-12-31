using System.Reflection;
using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;

namespace BountyBoard.Server.Patches;

// bot names come from a pool of millions now, so a random target name would never spawn. take the next generated pmc,
// rename it to the contract target, set its ai difficulty to the contract tier and drop the BD dogtag on the body.
[Injectable]
public class BotTargetPatch : AbstractPatch
{
    private static BountyService _bounty = null!;
    private static BotGeneratorHelper _botHelper = null!;
    private static ISptLogger<BotTargetPatch> _logger = null!;
    private static bool _loggedFirst;

    public BotTargetPatch(BountyService bounty, BotGeneratorHelper botHelper, ISptLogger<BotTargetPatch> logger)
    {
        _bounty = bounty;
        _botHelper = botHelper;
        _logger = logger;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(BotGenerator),
            "GenerateBot",
            [typeof(MongoId), typeof(BotBase), typeof(BotType), typeof(BotGenerationDetails)]
        );
    }

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, BotBase bot, BotGenerationDetails botGenerationDetails)
    {
        try
        {
            if (bot is null || botGenerationDetails is null || !botGenerationDetails.IsPmc)
            {
                return;
            }

            if (bot.Info is null || bot.Inventory?.Items is null || bot.Id is null)
            {
                return;
            }

            var bounty = _bounty.PickBountyForBot(sessionId);
            if (bounty is null)
            {
                return;
            }

            var markId = new MongoId();
            var markTpl = new MongoId(bounty.MarkTpl);
            var markItem = new Item
            {
                Id = markId,
                Template = markTpl,
                Upd = new Upd { StackObjectsCount = 1 },
            };

            var slots = new HashSet<EquipmentSlots>
            {
                EquipmentSlots.Backpack,
                EquipmentSlots.Pockets,
                EquipmentSlots.TacticalVest,
            };

            var placed = _botHelper.AddItemWithChildrenToEquipmentSlot(bot.Id.Value, slots, markId, markTpl, [markItem], bot.Inventory);
            if (placed != ItemAddedResult.SUCCESS)
            {
                _logger.Warning($"[BountyBoard] could not place the mark on a bot for {bounty.TargetName} ({placed}), will retry on the next bot.");
                return;
            }

            bot.Info.Nickname = bounty.TargetName;
            bot.Info.LowerNickname = bounty.TargetName.ToLowerInvariant();
            if (bot.Info.Settings is not null)
            {
                bot.Info.Settings.BotDifficulty = bounty.Difficulty;
            }

            _bounty.ConfirmMarkIssued(sessionId, bounty.QuestId, markId);

            if (!_loggedFirst)
            {
                _loggedFirst = true;
                _logger.Info($"[BountyBoard] target bot prepared: {bounty.TargetName} ({bounty.Difficulty}), mark {markId}");
            }
        }
        catch (Exception ex)
        {
            _logger?.Warning($"[BountyBoard] bot target patch failed: {ex.Message}");
        }
    }
}
