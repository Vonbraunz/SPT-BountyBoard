using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Path = System.IO.Path;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Utils.Json;

namespace BountyBoard.Server;

[Injectable(InjectionType.Singleton)]
public class BountyService(
    ISptLogger<BountyService> logger,
    BotTable botTable,
    ConfigStore configStore,
    MailSendService mailSendService,
    ItemHelper itemHelper,
    TemplateTable templateTable,
    LocaleTable localeTable,
    ProfileHelper profileHelper
)
{
    private const int MailStorageSeconds = 72 * 3600;
    private const string StartLevelGate = "start";

    private readonly object _gate = new();
    private readonly object _localeGate = new();
    private readonly Random _rng = new();
    private readonly Dictionary<MongoId, ProfileBountyState> _cache = new();
    private readonly Dictionary<string, string> _globalQuestLocale = new();

    private string _profilesDir = string.Empty;
    private List<string>? _firstNames;
    private List<string>? _lastNames;

    // ---- lifecycle -------------------------------------------------------------------

    public void Initialize()
    {
        _profilesDir = Path.Combine(configStore.ModPath, "data", "profiles");
        Directory.CreateDirectory(_profilesDir);

        // quest names live in the global locale dict as "<qid> name"; the rest of the text rides on the quest object itself.
        foreach (var (_, lazyLoad) in localeTable.Global)
        {
            lazyLoad.AddTransformer(data =>
            {
                if (data is null)
                {
                    return data;
                }

                lock (_localeGate)
                {
                    foreach (var (key, value) in _globalQuestLocale)
                    {
                        data[key] = value;
                    }
                }

                return data;
            });
        }

        RestoreFromDisk();
    }

    // quest templates are not persisted by spt, so rebuild them from the state files before the server loads profiles.
    // otherwise the DisabledModdedContent quest handler parks the profile's quest statuses as orphaned content.
    private void RestoreFromDisk()
    {
        lock (_gate)
        {
            foreach (var file in Directory.EnumerateFiles(_profilesDir, "*.json"))
            {
                try
                {
                    var stem = Path.GetFileNameWithoutExtension(file);
                    if (stem.Length != 24)
                    {
                        continue;
                    }

                    var sessionId = new MongoId(stem);
                    var state = JsonSerializer.Deserialize<ProfileBountyState>(File.ReadAllText(file), ConfigStore.Json);
                    if (state?.Bounties is not { Count: > 0 })
                    {
                        continue;
                    }

                    _cache[sessionId] = state;

                    // older state files have no quest ids, they roll fresh on first login instead of half-restoring
                    if (state.Bounties.Any(b => string.IsNullOrEmpty(b.QuestId) || string.IsNullOrEmpty(b.ConditionId)))
                    {
                        continue;
                    }

                    foreach (var bounty in state.Bounties)
                    {
                        ApplyQuestTemplate(bounty);
                    }
                }
                catch (Exception ex)
                {
                    logger.Warning($"[BountyBoard] could not restore state {Path.GetFileName(file)}: {ex.Message}");
                }
            }
        }
    }

    // ---- state -----------------------------------------------------------------------

    public ProfileBountyState GetState(MongoId sessionId)
    {
        lock (_gate)
        {
            return GetStateLocked(sessionId);
        }
    }

    private ProfileBountyState GetStateLocked(MongoId sessionId)
    {
        if (_cache.TryGetValue(sessionId, out var cached))
        {
            return cached;
        }

        ProfileBountyState? state = null;
        var path = StatePath(sessionId);

        if (File.Exists(path))
        {
            try
            {
                state = JsonSerializer.Deserialize<ProfileBountyState>(File.ReadAllText(path), ConfigStore.Json);
            }
            catch (Exception ex)
            {
                logger.Warning($"[BountyBoard] unreadable bounty state for {sessionId} ({ex.Message}), starting a fresh cycle.");
            }
        }

        if (state?.Bounties is not { Count: > 0 })
        {
            state = Generate(sessionId);
            Save(sessionId, state);
        }

        _cache[sessionId] = state;
        return state;
    }

    private bool ShouldRotate(ProfileBountyState state)
    {
        if (state.NeedsRotation || state.Bounties.Count == 0)
        {
            return true;
        }

        if (state.Bounties.Any(b => string.IsNullOrEmpty(b.QuestId) || string.IsNullOrEmpty(b.ConditionId)))
        {
            return true;
        }

        if (state.Bounties.All(b => b.IsCompleted))
        {
            return true;
        }

        var refreshHours = configStore.Config.RefreshHours;
        return refreshHours > 0 && (DateTime.UtcNow - state.GeneratedAt).TotalHours >= refreshHours;
    }

    // called from the quest list prefix. rotates if a cycle is done and makes sure the profile carries a status for every contract.
    public void PrepareForQuestList(MongoId sessionId)
    {
        lock (_gate)
        {
            var state = GetStateLocked(sessionId);
            if (ShouldRotate(state))
            {
                state = Generate(sessionId);
                _cache[sessionId] = state;
                Save(sessionId, state);
                ApplyNewCycleToProfile(sessionId, state);
                return;
            }

            EnsureStatuses(sessionId, state);
        }
    }

    public ClientBountyState GetClientState(MongoId sessionId)
    {
        lock (_gate)
        {
            var state = GetStateLocked(sessionId);
            return new ClientBountyState(
                state.Bounties.Where(b => !b.IsCompleted).Select(b => b.TargetName).ToList(),
                state.GeneratedAt
            );
        }
    }

    // ---- bot marking -----------------------------------------------------------------

    // picked from the GenerateBot postfix. returns an open contract whose bot has not been spawned (or whose mark was lost).
    public Bounty? PickBountyForBot(MongoId sessionId)
    {
        lock (_gate)
        {
            if (!_cache.ContainsKey(sessionId) && !File.Exists(StatePath(sessionId)))
            {
                return null;
            }

            var state = GetStateLocked(sessionId);
            if (state.NeedsRotation)
            {
                return null;
            }

            var inventory = profileHelper.GetPmcProfile(sessionId)?.Inventory?.Items;

            foreach (var bounty in state.Bounties)
            {
                if (bounty.IsCompleted || string.IsNullOrEmpty(bounty.MarkTpl))
                {
                    continue;
                }

                // a mark already sitting in the player's stash: don't hand out a second one
                if (bounty.MarkItemId is not null && inventory is not null && inventory.Any(i => i.Id.ToString() == bounty.MarkItemId))
                {
                    continue;
                }

                return bounty;
            }

            return null;
        }
    }

    public void ConfirmMarkIssued(MongoId sessionId, string questId, MongoId markItemId)
    {
        lock (_gate)
        {
            var state = GetStateLocked(sessionId);
            var bounty = state.Bounties.FirstOrDefault(b => b.QuestId == questId);
            if (bounty is null)
            {
                return;
            }

            bounty.MarkItemId = markItemId.ToString();
            Save(sessionId, state);
            logger.Info($"[BountyBoard] target spawned: {bounty.TargetName} ({bounty.Difficulty}), mark item {markItemId}");
        }
    }

    // ---- hand-in and payout ----------------------------------------------------------

    public HandoverCheck ValidateHandover(MongoId sessionId, MongoId questId, MongoId conditionId, List<IdWithCount>? items)
    {
        try
        {
            lock (_gate)
            {
                var state = GetStateLocked(sessionId);
                var bounty = state.Bounties.FirstOrDefault(b => b.QuestId == questId.ToString());
                if (bounty is null)
                {
                    return new HandoverCheck(false, null);
                }

                if (bounty.IsCompleted)
                {
                    return new HandoverCheck(true, "That contract is already closed.");
                }

                if (string.IsNullOrEmpty(bounty.MarkItemId))
                {
                    return new HandoverCheck(true, $"{bounty.TargetName} hasn't been seen yet. No tag, no hand-in.");
                }

                if (string.IsNullOrEmpty(bounty.ConditionId) || !string.Equals(bounty.ConditionId, conditionId.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    return new HandoverCheck(true, "Wrong condition for this contract.");
                }

                var handed = items ?? [];
                if (handed.Count == 0)
                {
                    return new HandoverCheck(true, $"Hand in {bounty.TargetName}'s dogtag.");
                }

                foreach (var item in handed)
                {
                    if (!string.Equals(item.Id.ToString(), bounty.MarkItemId, StringComparison.OrdinalIgnoreCase))
                    {
                        return new HandoverCheck(true, $"That dogtag is not {bounty.TargetName}'s. Find the one with their name on it.");
                    }
                }

                return new HandoverCheck(true, null);
            }
        }
        catch (Exception ex)
        {
            logger.Warning($"[BountyBoard] handover check blew up: {ex.Message}");
            return new HandoverCheck(false, null);
        }
    }

    // called from the CompleteQuest postfix. pays out only when the handover counter proves the tag was handed in.
    public void Settle(MongoId sessionId, MongoId questId)
    {
        lock (_gate)
        {
            var state = GetStateLocked(sessionId);
            var bounty = state.Bounties.FirstOrDefault(b => b.QuestId == questId.ToString());
            if (bounty is null || bounty.IsCompleted)
            {
                return;
            }

            var pmc = profileHelper.GetPmcProfile(sessionId);
            var conditionId = new MongoId(bounty.ConditionId);
            pmc?.TaskConditionCounters?.TryGetValue(conditionId, out var counter);
            if (pmc?.TaskConditionCounters is null || !pmc.TaskConditionCounters.TryGetValue(conditionId, out counter) || (counter?.Value ?? 0) < 1)
            {
                logger.Warning($"[BountyBoard] {sessionId} completed {questId} without handing in the mark, no payout.");
                return;
            }

            bounty.IsCompleted = true;

            var diff = configStore.GetDifficulty(bounty.Difficulty);
            SendPayout(sessionId, bounty, diff);

            if (state.Bounties.All(b => b.IsCompleted))
            {
                // rotations happen on the next quest list fetch so the client finishes seeing this quest as complete first
                state.NeedsRotation = true;
                logger.Success("[BountyBoard] last open contract closed, new cycle rolls on next task list refresh.");
            }

            Save(sessionId, state);
            logger.Success($"[BountyBoard] {sessionId} closed the contract on {bounty.TargetName} ({bounty.Difficulty}).");
        }
    }

    private void SendPayout(MongoId sessionId, Bounty bounty, DifficultyConfig diff)
    {
        var items = new List<Item>();

        if (diff.Cash > 0)
        {
            var root = new Item
            {
                Id = new MongoId(),
                Template = new MongoId(configStore.Config.CurrencyTpl),
                Upd = new Upd { StackObjectsCount = diff.Cash },
            };

            items.AddRange(itemHelper.SplitStackIntoSeparateItems(root).SelectMany(stack => stack));
        }

        var package = RollPackage(diff);
        if (package is not null)
        {
            foreach (var entry in package.Items)
            {
                if (string.IsNullOrWhiteSpace(entry.Tpl) || entry.Count < 1)
                {
                    continue;
                }

                items.Add(
                    new Item
                    {
                        Id = new MongoId(),
                        Template = new MongoId(entry.Tpl),
                        Upd = new Upd { StackObjectsCount = entry.Count },
                    }
                );
            }
        }

        var packageNames = package is null ? "nothing" : string.Join(", ", package.Items.Select(i => $"{i.Count}x {i.Tpl}"));
        var text =
            $"{bounty.Difficulty.ToUpperInvariant()} CONTRACT PAID\n\n" +
            $"Target: {bounty.TargetName}\n" +
            $"Cash: {diff.Cash:N0} RUB\n" +
            $"Package: {packageNames}\n\n" +
            "The tag was the only thing that mattered. Spend it before someone comes looking for you.";

        mailSendService.SendDirectNpcMessageToPlayer(sessionId, PalachTrader.TraderId, MessageType.MessageWithItems, text, items, MailStorageSeconds);
    }

    private RewardPackage? RollPackage(DifficultyConfig diff)
    {
        var pool = diff.Packages.Where(p => p is { Items.Count: > 0 } && p.Weight > 0).ToList();
        if (pool.Count == 0)
        {
            return null;
        }

        var total = pool.Sum(p => p.Weight);
        var roll = _rng.Next(total);
        var running = 0;
        foreach (var package in pool)
        {
            running += package.Weight;
            if (roll < running)
            {
                return package;
            }
        }

        return pool[^1];
    }

    // ---- cycle generation and quest plumbing -----------------------------------------

    private ProfileBountyState Generate(MongoId sessionId)
    {
        EnsureNamePools();
        var config = configStore.Config;
        var difficulties = config.Difficulties.Where(kv => kv.Value.Weight > 0).ToList();
        if (difficulties.Count == 0)
        {
            difficulties = config.Difficulties.ToList();
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bounties = new List<Bounty>();

        for (var slot = 0; slot < config.TargetCount; slot++)
        {
            string name;
            var attempts = 200;
            do
            {
                var first = _firstNames![_rng.Next(_firstNames.Count)];
                name = _lastNames is { Count: > 0 } ? $"{first} {_lastNames[_rng.Next(_lastNames.Count)]}".Trim() : first.Trim();
            } while (!used.Add(name) && attempts-- > 0);

            var diff = PickDifficulty(difficulties);

            var bounty = new Bounty
            {
                TargetName = name,
                Difficulty = diff.Key.ToLowerInvariant(),
                MarkTpl = diff.Value.MarkTpl,
                QuestId = DeriveId($"{sessionId}:bounty:quest:{slot}").ToString(),
                ConditionId = DeriveId($"{sessionId}:bounty:cond:{slot}").ToString(),
            };

            bounties.Add(bounty);
            ApplyQuestTemplate(bounty);
        }

        logger.Info($"[BountyBoard] rolling a new cycle for {sessionId}: {string.Join(", ", bounties.Select(b => $"{b.TargetName} [{b.Difficulty}]"))}");

        return new ProfileBountyState
        {
            GeneratedAt = DateTime.UtcNow,
            NeedsRotation = false,
            Bounties = bounties,
        };
    }

    private KeyValuePair<string, DifficultyConfig> PickDifficulty(List<KeyValuePair<string, DifficultyConfig>> pool)
    {
        var total = pool.Sum(kv => kv.Value.Weight);
        var roll = _rng.Next(Math.Max(total, 1));
        var running = 0;
        foreach (var entry in pool)
        {
            running += entry.Value.Weight;
            if (roll < running)
            {
                return entry;
            }
        }

        return pool[^1];
    }

    private static MongoId DeriveId(string seed)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(seed));
        return new MongoId(Convert.ToHexString(hash).AsSpan(0, 24));
    }

    private void ApplyQuestTemplate(Bounty bounty)
    {
        if (string.IsNullOrEmpty(bounty.QuestId) || string.IsNullOrEmpty(bounty.ConditionId))
        {
            return;
        }

        var quest = BuildQuest(bounty);
        templateTable.Quests[quest.Id] = quest;

        var qid = bounty.QuestId;
        lock (_localeGate)
        {
            _globalQuestLocale[$"{qid} name"] = $"{bounty.TargetName} [{bounty.Difficulty.ToUpperInvariant()}]";
        }
    }

    private Quest BuildQuest(Bounty bounty)
    {
        var qid = new MongoId(bounty.QuestId);
        var condId = new MongoId(bounty.ConditionId);
        var startCondId = DeriveId($"{bounty.QuestId}:{StartLevelGate}");
        var diff = configStore.GetDifficulty(bounty.Difficulty);
        var tier = bounty.Difficulty.ToUpperInvariant();
        var target = bounty.TargetName;

        var description =
            $"Palach's board has a name on it: {target}.\n\n" +
            $"Difficulty: {tier}\n" +
            $"Cut: {diff.Cash:N0} RUB paid by mail, plus a care package.\n\n" +
            $"{target} runs with a Black Division dogtag on them. Drop them, take the tag off the body and hand it in to close the contract.\n\n" +
            "Any tag will do? No. Wrong tag, no money.";

        var texts = new Dictionary<string, string>
        {
            [$"{qid} name"] = $"{target} [{tier}]",
            [$"{qid} description"] = description,
            [$"{qid} note"] = $"Kill {target} ({tier}) and hand in their BD dogtag.",
            [$"{qid} failMessageText"] = string.Empty,
            [$"{qid} successMessageText"] = "Tag checks out. Payment is in your mail.",
            [$"{qid} startedMessageText"] = string.Empty,
            [$"{qid} acceptPlayerMessage"] = string.Empty,
            [$"{qid} declinePlayerMessage"] = string.Empty,
            [$"{qid} completePlayerMessage"] = string.Empty,
            [$"{qid} changeQuestMessageText"] = string.Empty,
            [$"{qid} whileAvailableMessageText"] = string.Empty,
            [condId.ToString()] = $"Hand in {target}'s BD dogtag to Palach",
        };

        var localization = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var language in localeTable.Global.Keys)
        {
            localization[language] = new Dictionary<string, string>(texts);
        }

        if (!localization.ContainsKey("en"))
        {
            localization["en"] = new Dictionary<string, string>(texts);
        }

        return new Quest
        {
            Id = qid,
            CanShowNotificationsInGame = true,
            Conditions = new QuestConditionTypes
            {
                // level gate keeps the template out of everyone else's task list. owners short circuit via their profile status.
                AvailableForStart =
                [
                    new QuestCondition
                    {
                        Id = startCondId,
                        Index = 0,
                        CompareMethod = ">=",
                        DynamicLocale = false,
                        GlobalQuestCounterId = string.Empty,
                        VisibilityConditions = [],
                        ParentId = string.Empty,
                        Value = 100,
                        ConditionType = "Level",
                    },
                ],
                AvailableForFinish =
                [
                    new QuestCondition
                    {
                        Id = condId,
                        Index = 0,
                        DynamicLocale = false,
                        GlobalQuestCounterId = string.Empty,
                        VisibilityConditions = [],
                        ParentId = string.Empty,
                        Target = new ListOrT<string>([bounty.MarkTpl], null),
                        Value = 1,
                        OnlyFoundInRaid = false,
                        DogtagLevel = 0,
                        MaxDurability = 100,
                        MinDurability = 0,
                        ConditionType = "HandoverItem",
                    },
                ],
                Fail = [],
            },
            Description = $"{qid} description",
            FailMessageText = $"{qid} failMessageText",
            Name = $"{qid} name",
            Note = $"{qid} note",
            TraderId = PalachTrader.TraderId,
            Location = "any",
            Image = string.Empty,
            Type = QuestTypeEnum.PickUp,
            IsStoryQuest = false,
            IsKey = false,
            Restartable = false,
            InstantComplete = false,
            SecretQuest = false,
            StartedMessageText = $"{qid} startedMessageText",
            SuccessMessageText = $"{qid} successMessageText",
            AcceptPlayerMessage = $"{qid} acceptPlayerMessage",
            AcceptanceAndFinishingSource = "eft",
            DeclinePlayerMessage = $"{qid} declinePlayerMessage",
            CompletePlayerMessage = $"{qid} completePlayerMessage",
            ChangeQuestMessageText = $"{qid} changeQuestMessageText",
            Side = "Pmc",
            ProgressSource = "eft",
            RankingModes = [],
            GameModes = [],
            ArenaLocations = [],
            Status = QuestStatusEnum.Locked,
            Rewards = new Dictionary<string, List<Reward>> { ["Started"] = [], ["Success"] = [], ["Fail"] = [] },
            Localization = localization,
        };
    }

    // fresh cycle: put every contract back into the task list as started, wipe old handover counters
    private void ApplyNewCycleToProfile(MongoId sessionId, ProfileBountyState state)
    {
        var pmc = profileHelper.GetPmcProfile(sessionId);
        if (pmc is null)
        {
            return;
        }

        pmc.Quests ??= [];
        pmc.TaskConditionCounters ??= [];
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        foreach (var bounty in state.Bounties)
        {
            var qid = new MongoId(bounty.QuestId);
            pmc.TaskConditionCounters.Remove(new MongoId(bounty.ConditionId));

            var status = pmc.Quests.FirstOrDefault(q => q.QId == qid);
            if (status is null)
            {
                pmc.Quests.Add(NewStartedStatus(qid, now));
                continue;
            }

            status.Status = QuestStatusEnum.Started;
            status.StartTime = now;
            status.StatusTimers = new Dictionary<QuestStatusEnum, double> { [QuestStatusEnum.Started] = now };
            status.CompletedConditions = [];
            status.AvailableAfter = 0;
        }
    }

    // routine list fetch: only make sure the profile has a status for each contract, never touch progress
    private void EnsureStatuses(MongoId sessionId, ProfileBountyState state)
    {
        var pmc = profileHelper.GetPmcProfile(sessionId);
        if (pmc is null)
        {
            return;
        }

        pmc.Quests ??= [];
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        foreach (var bounty in state.Bounties)
        {
            var qid = new MongoId(bounty.QuestId);
            if (pmc.Quests.All(q => q.QId != qid))
            {
                pmc.Quests.Add(NewStartedStatus(qid, now));
            }
        }
    }

    private static QuestStatus NewStartedStatus(MongoId qid, long now)
    {
        return new QuestStatus
        {
            QId = qid,
            Status = QuestStatusEnum.Started,
            StartTime = now,
            StatusTimers = new Dictionary<QuestStatusEnum, double> { [QuestStatusEnum.Started] = now },
            CompletedConditions = [],
            AvailableAfter = 0,
        };
    }

    // ---- name pools ------------------------------------------------------------------

    private void EnsureNamePools()
    {
        if (_firstNames is { Count: > 0 })
        {
            return;
        }

        var firsts = new List<string>();
        var lasts = new List<string>();
        var types = botTable.Types;

        foreach (var key in new[] { "usec", "bear" })
        {
            if (types.TryGetValue(key, out var botType) && botType is not null)
            {
                firsts.AddRange(botType.FirstNames ?? []);
                if (botType.LastNames is not null)
                {
                    lasts.AddRange(botType.LastNames);
                }
            }
        }

        if (firsts.Count == 0)
        {
            foreach (var (_, botType) in types)
            {
                if (botType is null)
                {
                    continue;
                }

                firsts.AddRange(botType.FirstNames ?? []);
                if (botType.LastNames is not null)
                {
                    lasts.AddRange(botType.LastNames);
                }
            }
        }

        firsts = firsts.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        lasts = lasts.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (firsts.Count == 0)
        {
            logger.Warning("[BountyBoard] pmc name pools are empty, falling back to placeholder names.");
            firsts = ["Alpha", "Bravo", "Charlie", "Delta", "Echo", "Foxtrot"];
            lasts = [];
        }

        _firstNames = firsts;
        _lastNames = lasts;
    }

    // ---- persistence -----------------------------------------------------------------

    private string StatePath(MongoId sessionId)
    {
        return Path.Combine(_profilesDir, $"{sessionId}.json");
    }

    private void Save(MongoId sessionId, ProfileBountyState state)
    {
        try
        {
            File.WriteAllText(StatePath(sessionId), JsonSerializer.Serialize(state, ConfigStore.Json));
        }
        catch (Exception ex)
        {
            logger.Error($"[BountyBoard] could not save bounty state for {sessionId}: {ex.Message}");
        }
    }
}

public record HandoverCheck(bool Ours, string? Error);

public record ClientBountyState(
    [property: System.Text.Json.Serialization.JsonPropertyName("targets")] List<string> Targets,
    [property: System.Text.Json.Serialization.JsonPropertyName("generatedAt")] DateTime GeneratedAt
);
