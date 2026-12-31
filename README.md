# Bounty Board - SPT 5.0.1 rebuild

A bounty contract system for **Single Player Tarkov 5.0.1** (EFT 1.3.5.48982, BepInEx 6 / IL2CPP server + client mods).

> Status: experimental rebuild for SPT 5.0.1, currently parked. It is a ground-up rewrite of the 4.x release, not a port: the old messenger bot, dogtag checks and trader barter hand-in are gone. The 4.x version stays on the `main` branch.

A fixer named **Palach** sits in your trader list with a rotating board of contracts. Each contract names a PMC and a difficulty tier. When a raid spawns PMCs, that target is born at the contract's AI difficulty carrying a Black Division dogtag. Kill them, take the tag off the body, hand it in on the task, and Palach mails you the cut.

## Features

- **Contracts in the Tasks tab**, one per profile slot, under Palach. No messenger spam, no chat commands.
- **Difficulty tiers tied to real PMC AI difficulty**: `easy`, `normal`, `hard`, `impossible` (weighted roll, configurable).
- **Marks are BD dogtags**: the target carries the tier's Black Division dogtag and that exact tag is what closes the hand-in.
- **Server-side hand-in validation**: the tag's item id must match the one minted for that contract, so another dogtag of the same template is rejected with a message.
- **Reward packages**: per-tier cash plus one weighted item package, mailed by Palach on completion. Fully config driven.
- **Per-profile cycles**: rotating targets, 24h refresh (configurable) or rollover when the last contract is closed.
- **Optional client mod**: raid notifications for targets on your board and an in-raid scan key (`O` by default).

## Requirements

- SPT 5.0.1 server (SPTushonka 5.0.1 packages)
- SPT 5.0.1 client with BepInEx 6 (IL2CPP) for the optional client mod

## Installation

Release layout:

```
<SPT Root>/
  SPT_Runtime/user/mods/BountyBoard/
      BountyBoard.Server.dll
      config.json
      palach.png
  BepInEx/plugins/
      BountyBoard.Client.dll     (optional)
```

Start the server. Palach appears in the trader list, and his contracts appear in the Tasks tab.

## How it works

1. **Contract roll.** Every profile gets `TargetCount` contracts on first quest list fetch, and again whenever a cycle expires or every contract is closed. Each contract rolls a difficulty tier by weight and a target name from the PMC name pools.
2. **Target spawn.** In raid, the next generated PMC for a contract is renamed to the target, given the tier's AI difficulty, and carries the tier's BD dogtag (Backpack, Pockets or Tactical Vest). If a target's tag is lost, the next spawn of that target gets a fresh one.
3. **Hand-in.** The contract's hand-in line wants the tier's dogtag. The server checks the handed item's id against the tag it minted for that contract.
4. **Payout.** Completing the task mails cash (`Cash`) plus one weighted package from `Packages` from Palach.

### Tier to mark mapping (defaults)

| Tier | Weight | Mark | Cash |
|---|---|---|---|
| `easy` | 30 | BD dogtag \| Ferrum (`6a461aed7391ab085a093760`) | 250,000 |
| `normal` | 40 | BD dogtag \| Ferrum (`6a461aed7391ab085a093760`) | 500,000 |
| `hard` | 20 | BD dogtag \|\| Green (`6a461bf82b2264dbe10d0ee6`) | 900,000 |
| `impossible` | 10 | BD dogtag \|\|\| Red (`6a461c41ec88c6b9a509fb17`) | 1,500,000 |

## Configuration

`SPT_Runtime/user/mods/BountyBoard/config.json`:

```json
{
  "TargetCount": 3,
  "RefreshHours": 24,
  "CurrencyTpl": "5449016a4bdc2d6f028b456f",
  "Difficulties": {
    "easy": {
      "Weight": 30,
      "MarkTpl": "6a461aed7391ab085a093760",
      "Cash": 250000,
      "Packages": [
        {
          "Weight": 50,
          "Items": [
            { "Tpl": "544fb45d4bdc2dee738b4568", "Count": 1 },
            { "Tpl": "590c678286f77426c9660122", "Count": 1 }
          ]
        }
      ]
    }
  }
}
```

| Field | Meaning |
|---|---|
| `TargetCount` | Contracts per cycle |
| `RefreshHours` | Hours before a cycle rolls regardless of completion (`0` disables timed refresh) |
| `CurrencyTpl` | Cash item template used for payouts |
| `Difficulties.<tier>.Weight` | Roll weight for the tier |
| `Difficulties.<tier>.MarkTpl` | BD dogtag the target carries and the contract wants handed in |
| `Difficulties.<tier>.Cash` | Cash mailed on completion |
| `Difficulties.<tier>.Packages` | Weighted item packages, one rolls per completion (`Items: [{ Tpl, Count }]`) |

Tiers are merged over built-in defaults on load, so a partial `Difficulties` block only overrides the keys it names. Defaults exist for `easy`, `normal`, `hard` and `impossible`.

## Client mod

Optional. `BountyBoard.Client.dll` in `BepInEx/plugins/`:

| Setting | Default | Description |
|---|---|---|
| `Scan Target Key` | `O` | Shows which targets from your board are alive in the current raid |

It also fires a toast when a target is spotted in raid and when one goes down.

## Building

```
dotnet build BountyBoard.Server\BountyBoard.Server.csproj -c Debug
dotnet build BountyBoard.Client\BountyBoard.Client.csproj -c Debug
```

Debug builds deploy into the SPT install path set by `SPTPath` in `Shared.props` (defaults to `F:\SPT\5.x Dev`). Server targets `net10.0` with the `SPTushonka.* 5.0.1` packages, client targets `net10.0` with `BepInEx.Unity.IL2CPP`, `EscapeFromTushonka.GameLibs` and `SPTushonka.Modules`.

## Notes

- Per-profile state lives in `SPT_Runtime/user/mods/BountyBoard/data/profiles/<sessionId>.json` (targets, tiers, mark item ids).
- Quest templates are rebuilt from those state files on server boot; SPT does not persist modded quest templates.
- SPT_Data is never modified. Trader locale strings are injected in memory at load.
- Known gaps in this rebuild: hunter system from 4.x is not implemented (config section reserved); forced target difficulty only changes the bot profile's AI difficulty field, health/skills/loot come from the spawn difficulty; everything was last verified against the server routes, not in a full raid.

## License

MIT.
