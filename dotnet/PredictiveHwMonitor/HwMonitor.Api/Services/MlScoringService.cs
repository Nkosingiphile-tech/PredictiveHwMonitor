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

    public async Task<DiskScoreResponse?> ScoreDiskAsync(
    DiskSmartRequest request,
    CancellationToken ct = default)
    {
        try
        {
            var response = await httpClient.PostAsJsonAsync("/score/disk", request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Python disk scoring returned {StatusCode} for {Machine}/{Serial}",
                    response.StatusCode, request.MachineName, request.DriveSerial);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<DiskScoreResponse>(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                "Skipping disk ML scoring for {Machine}: {Reason}",
                request.MachineName, ex.Message);
            return null;
        }
    }
}