using SPTarkov.Server.Core.Models.Spt.Mod;
using Range = SemanticVersioning.Range;
using Version = SemanticVersioning.Version;

namespace BountyBoard;

/// <summary>
/// Required mod metadata for SPT 4.1.x. Replaces the former package.json / AbstractModMetadata pattern.
/// </summary>
public class ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.vonbraunz.bountyboard";
    public string Name { get; init; } = "Bounty Board";
    public string Author { get; init; } = "DrBraun";
    public List<string>? Contributors { get; init; }
    public Version Version { get; init; } = new("2.1.0");
    public Range SptVersion { get; init; } = new("~4.1.0");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/Vonbraunz/SPT-BountyBoard";
    public string License { get; init; } = "MIT";
}
