using System.Net.Http.Json;
using HwMonitor.Contracts;

namespace HwMonitor.Api.Services;

public class MlScoringService(
    HttpClient httpClient,
    ILogger<MlScoringService> logger)
{
    public async Task<ThermalScoreResponse?> ScoreThermalAsync(
        ThermalWindowRequest request,
        CancellationToken ct = default)
    {
        try
        {
            var response = await httpClient.PostAsJsonAsync("/score/thermal", request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Python ML service returned {StatusCode} for {Machine}",
                    response.StatusCode, request.MachineName);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<ThermalScoreResponse>(ct);
        }
        catch (Exception ex)
        {
            // Never let an unreachable ML service block telemetry persistence
            logger.LogWarning(
                "Skipping ML scoring for {Machine}: {Reason}",
                request.MachineName, ex.Message);
            return null;
        }
    }
}