using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Dialogue;
using SPTarkov.Server.Core.Helpers.Dialogue.Commando;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Services.Locales;

namespace BountyBoard;

// SPT 4.1's Injectable ctor dropped the middle typeId positional parameter
// (it's now TypeId-as-property only, unset/null by default).
[Injectable(InjectionType.Scoped, int.MaxValue)]
public class BountyBoardBot(
    ISptLogger<AbstractDialogChatBot> logger,
    MailSendService mailSendService,
    ServerLocalisationService localisationService,
    IEnumerable<IChatCommand> chatCommands
) : AbstractDialogChatBot(logger, mailSendService, localisationService, chatCommands)
{
    public override UserDialogInfo GetChatBot() => new()
    {
        Id  = "674db14ed849a3727ef24da1",
        Aid = 8_675_309,
        Info = new UserDialogDetails
        {
            Nickname               = "Bounty Board",
            Side                   = "Usec",
            Level                  = 99,
            MemberCategory         = MemberCategory.Developer,
            SelectedMemberCategory = MemberCategory.Developer
        }
    };

    protected override string GetUnrecognizedCommandMessage() =>
        "Unknown command.\n\nType  bounty list  to see active contracts.\nType  bounty claim  to collect rewards.";
}
