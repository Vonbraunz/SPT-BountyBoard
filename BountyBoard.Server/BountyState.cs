namespace BountyBoard.Server;

// one file per profile under data/profiles/<sessionId>.json
public class ProfileBountyState
{
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    public bool NeedsRotation { get; set; }
    public List<Bounty> Bounties { get; set; } = [];
}

public class Bounty
{
    public string TargetName { get; set; } = string.Empty;

    // spt bot difficulty string: easy / normal / hard / impossible. also the reward tier key.
    public string Difficulty { get; set; } = "normal";

    // BD dogtag the target carries. doubles as the handover item tpl.
    public string MarkTpl { get; set; } = string.Empty;

    // stable per profile slot across cycles, so the task entry can be reused instead of piling up quests.
    public string QuestId { get; set; } = string.Empty;
    public string ConditionId { get; set; } = string.Empty;

    // id of the dogtag item that was dropped into the target bot. the only proof the kill happened.
    public string? MarkItemId { get; set; }

    public bool IsCompleted { get; set; }
}
