using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using SPTushonka.Common.Http;

namespace BountyBoard.Client;

public static class BountyApi
{
    // filled on a worker thread, picked up by the raid component on the main thread.
    public static volatile string[] Latest;

    public static async Task Fetch()
    {
        try
        {
            var json = await RequestHandler.GetJsonAsync("/bounty/state");
            var targets = new List<string>();

            using (var doc = JsonDocument.Parse(json))
            {
                if (doc.RootElement.TryGetProperty("targets", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var element in arr.EnumerateArray())
                    {
                        var name = element.GetString();
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            targets.Add(name.Trim());
                        }
                    }
                }
            }

            Latest = targets.ToArray();
            Plugin.Info($"board pulled: {targets.Count} open contract(s).");
        }
        catch (Exception ex)
        {
            Plugin.Warn("could not pull the board: " + ex.Message);
            Latest = [];
        }
    }
}
