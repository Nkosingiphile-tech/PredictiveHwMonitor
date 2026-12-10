using HwMonitor.Api.Data;
using HwMonitor.Api.Hubs;
using HwMonitor.Api.Services;
using HwMonitor.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace HwMonitor.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DiskHealthController(
    MonitorDbContext db,
    IConfiguration config,
    MlScoringService mlService,
    IHubContext<TelemetryHub> hub) : ControllerBase
{
    [HttpPost("score")]
    public async Task<IActionResult> ScoreDrive(
        [FromBody] DiskSmartRequest request,
        CancellationToken ct)
    {
        var expectedKey = config["ApiSecurity:AgentKey"];
        if (!Request.Headers.TryGetValue("X-Agent-Key", out var providedKey) ||
            providedKey != expectedKey)
        {
            return Unauthorized("Invalid or missing X-Agent-Key header.");
        }

        var score = await mlService.ScoreDiskAsync(request, ct);
        if (score is null)
        {
            return StatusCode(503, "Python ML disk scoring service is currently unavailable.");
        }

        var machine = await db.Machines
            .FirstOrDefaultAsync(m => m.MachineName == request.MachineName, ct);

        if (machine is null)
        {
            machine = new Machine
            {
                MachineName = request.MachineName,
                FirstSeenUtc = DateTime.UtcNow,
                LastSeenUtc = DateTime.UtcNow
            };
            db.Machines.Add(machine);
        }
        else
        {
            machine.LastSeenUtc = DateTime.UtcNow;
        }

        if (score.RiskTier is "Warning" or "Critical")
        {
            var driversText = score.TopRiskDrivers.Count > 0
                ? string.Join(", ", score.TopRiskDrivers.Select(d => $"{d.Feature} (+{d.Impact:0.00})"))
                : "multiple S.M.A.R.T. indicators";

            var alert = new HealthAlert
            {
                Machine = machine,
                TimestampUtc = DateTime.UtcNow,
                Severity = score.RiskTier,
                Metric = "DiskFailureML",
                Message = $"Drive {score.DriveSerial} 14-day failure risk {score.FailureProbability14d:P1}. " +
                          $"Top drivers: {driversText}."
            };

            db.HealthAlerts.Add(alert);
            await db.SaveChangesAsync(ct);

            await hub.Clients.All.SendAsync("AlertRaised", new
            {
                machine.MachineName,
                alert.TimestampUtc,
                alert.Severity,
                alert.Metric,
                alert.Message
            }, ct);
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }

        await hub.Clients.All.SendAsync("DiskScored", score, ct);

        return Ok(score);
    }
}