using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Utils;

namespace BountyBoard.Server;

// the client mod asks for this at raid start. no file poking through the SPT folder anymore.
[Injectable(TypePriority = OnLoadOrder.Routers + 1)]
public class BountyRouter(JsonUtil jsonUtil, BountyService bountyService)
    : StaticRouter(
        jsonUtil,
        [
            new RouteAction(
                "/bounty/state",
                async (url, info, sessionId, output, cancellationToken) =>
                    jsonUtil.Serialize(bountyService.GetClientState(sessionId))
            ),
        ]
    ) { }
