using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;

namespace BountyBoard.Server;

// trader registration stage so palach is in the table before tradercallbacks.load runs (700000) and restocks it.
[Injectable(TypePriority = OnLoadOrder.TraderRegistration)]
public class BountyBoardLoad(
    ISptLogger<BountyBoardLoad> logger,
    ConfigStore configStore,
    BountyService bountyService,
    PalachTrader palach,
    IEnumerable<IRuntimePatch> patches
) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        logger.Info("[BountyBoard] loading v3.0.0 (SPT 5.0.1)");

        configStore.Initialize(Assembly.GetExecutingAssembly());
        bountyService.Initialize();
        palach.Register();

        var enabled = 0;
        foreach (var patch in patches)
        {
            patch.Enable();
            enabled++;
        }

        logger.Success($"[BountyBoard] ready. palach is in the trader list, {enabled} patch(es) enabled.");
        return Task.CompletedTask;
    }
}
