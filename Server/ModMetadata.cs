using SPTarkov.Server.Core.Models.Spt.Mod;

namespace BountyBoard;


/// Replaces the old package.json — required for all SPT mods.
/// All properties must be overridden; unused ones may be left null.
// SPT 4.1 replaced AbstractModMetadata + IModWebMetadata with a single IModMetadata
// interface. IsBundleMod is gone; HasPrepatcher is new (unrelated to this mod).

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.vonbraunz.bountyboard";
    public string Name { get; init; } = "Bounty Board";
    public string Author { get; init; } = "DrBraun";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("2.0.1");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.2");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
}
