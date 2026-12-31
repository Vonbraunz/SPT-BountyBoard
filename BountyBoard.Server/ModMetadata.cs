using SPTarkov.Server.Core.Models.Spt.Mod;

namespace BountyBoard.Server;

// same as the 4.1 build. 5.0.1 kept IModMetadata as-is, only the spt version range moved.
public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.vonbraunz.bountyboard";
    public string Name { get; init; } = "Bounty Board";
    public string Author { get; init; } = "DrBraun";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("3.1.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.1");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/Vonbraunz/SPT-BountyBoard";
    public string License { get; init; } = "MIT";
}
