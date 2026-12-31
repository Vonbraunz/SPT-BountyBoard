namespace BountyBoard.Server;

public class BountyConfig
{
    public int TargetCount { get; set; } = 3;
    public int RefreshHours { get; set; } = 24;
    public string CurrencyTpl { get; set; } = "5449016a4bdc2d6f028b456f"; // roubles
    public Dictionary<string, DifficultyConfig> Difficulties { get; set; } = Defaults();
    public HunterConfig Hunters { get; set; } = new();

    public static Dictionary<string, DifficultyConfig> Defaults()
    {
        return new Dictionary<string, DifficultyConfig>(StringComparer.OrdinalIgnoreCase)
        {
            ["easy"] = new()
            {
                Weight = 30,
                MarkTpl = "6a461aed7391ab085a093760", // BD dogtag | Ferrum
                Cash = 250_000,
                Packages =
                [
                    new() { Weight = 50, Items = [new() { Tpl = "544fb45d4bdc2dee738b4568", Count = 1 }, new() { Tpl = "590c678286f77426c9660122", Count = 1 }] }, // salewa + ifak
                    new() { Weight = 50, Items = [new() { Tpl = "590c657e86f77412b013051d", Count = 1 }] }, // grizzly
                ],
            },
            ["normal"] = new()
            {
                Weight = 40,
                MarkTpl = "6a461aed7391ab085a093760", // BD dogtag | Ferrum
                Cash = 500_000,
                Packages =
                [
                    new() { Weight = 50, Items = [new() { Tpl = "590c657e86f77412b013051d", Count = 1 }, new() { Tpl = "5d02778e86f774203e7dedbe", Count = 1 }] }, // grizzly + cms
                    new() { Weight = 50, Items = [new() { Tpl = "590c661e86f7741e566b646a", Count = 2 }] }, // car first aid x2
                ],
            },
            ["hard"] = new()
            {
                Weight = 20,
                MarkTpl = "6a461bf82b2264dbe10d0ee6", // BD dogtag || Green
                Cash = 900_000,
                Packages =
                [
                    new() { Weight = 50, Items = [new() { Tpl = "590c657e86f77412b013051d", Count = 2 }] }, // grizzly x2
                    new() { Weight = 50, Items = [new() { Tpl = "5d02778e86f774203e7dedbe", Count = 2 }, new() { Tpl = "590c678286f77426c9660122", Count = 2 }] }, // cms x2 + ifak x2
                ],
            },
            ["impossible"] = new()
            {
                Weight = 10,
                MarkTpl = "6a461c41ec88c6b9a509fb17", // BD dogtag ||| Red
                Cash = 1_500_000,
                Packages =
                [
                    new() { Weight = 100, Items = [new() { Tpl = "590c657e86f77412b013051d", Count = 3 }, new() { Tpl = "5d02778e86f774203e7dedbe", Count = 2 }, new() { Tpl = "544fb45d4bdc2dee738b4568", Count = 2 }] }, // grizzly x3 + cms x2 + salewa x2
                ],
            },
        };
    }
}

public class DifficultyConfig
{
    public int Weight { get; set; } = 10;
    public string MarkTpl { get; set; } = string.Empty;
    public long Cash { get; set; }
    public List<RewardPackage> Packages { get; set; } = [];
}

public class RewardPackage
{
    public int Weight { get; set; } = 1;
    public List<RewardItem> Items { get; set; } = [];
}

public class RewardItem
{
    public string Tpl { get; set; } = string.Empty;
    public int Count { get; set; } = 1;
}

// hunter system is stage 2. config kept so old config files keep loading.
public class HunterConfig
{
    public bool Enabled { get; set; } = false;
    public int BaseChance { get; set; } = 25;
    public int ChancePerSurvival { get; set; } = 5;
    public int MaxChance { get; set; } = 100;
    public int EscortCount { get; set; } = 1;
    public string Difficulty { get; set; } = "hard";
    public int SpawnDelay { get; set; } = 180;
    public string Faction { get; set; } = "pmcUSEC";
}
