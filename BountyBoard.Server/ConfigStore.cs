using System.Reflection;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Server;

namespace BountyBoard.Server;

[Injectable(InjectionType.Singleton)]
public class ConfigStore(ISptLogger<ConfigStore> logger, ModHelper modHelper)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    public BountyConfig Config { get; private set; } = new();
    public string ModPath { get; private set; } = string.Empty;

    public void Initialize(Assembly modAssembly)
    {
        ModPath = modHelper.GetAbsolutePathToModFolder(modAssembly);
        var configPath = Path.Combine(ModPath, "config.json");

        if (!File.Exists(configPath))
        {
            logger.Warning("[BountyBoard] config.json missing, running with defaults.");
            Config = new BountyConfig();
        }
        else
        {
            try
            {
                Config = JsonSerializer.Deserialize<BountyConfig>(File.ReadAllText(configPath), Json) ?? new BountyConfig();
            }
            catch (Exception ex)
            {
                logger.Warning($"[BountyBoard] config.json did not parse ({ex.Message}), running with defaults.");
                Config = new BountyConfig();
            }
        }

        Normalize();
        logger.Info($"[BountyBoard] config: targets={Config.TargetCount}, refresh={Config.RefreshHours}h, tiers={string.Join(", ", Config.Difficulties.Select(kv => $"{kv.Key}:{kv.Value.Weight}"))}");
    }

    public DifficultyConfig GetDifficulty(string? key)
    {
        if (!string.IsNullOrEmpty(key) && Config.Difficulties.TryGetValue(key, out var diff) && diff is not null)
        {
            return diff;
        }

        return Config.Difficulties.TryGetValue("normal", out var normal) && normal is not null ? normal : new DifficultyConfig();
    }

    private void Normalize()
    {
        if (Config.TargetCount < 1)
        {
            Config.TargetCount = 1;
        }

        // merge whatever was on disk over the built-in tiers, case-insensitive keys
        var merged = new Dictionary<string, DifficultyConfig>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in BountyConfig.Defaults())
        {
            merged[key] = value;
        }

        if (Config.Difficulties is not null)
        {
            foreach (var (key, value) in Config.Difficulties)
            {
                if (string.IsNullOrWhiteSpace(key) || value is null)
                {
                    continue;
                }

                merged[key.ToLowerInvariant()] = value;
            }
        }

        foreach (var (key, value) in merged)
        {
            if (string.IsNullOrWhiteSpace(value.MarkTpl))
            {
                logger.Warning($"[BountyBoard] tier '{key}' has no markTpl, targets at that difficulty drop nothing.");
            }

            if (value.Weight < 0)
            {
                value.Weight = 0;
            }
        }

        Config.Difficulties = merged;
    }
}
