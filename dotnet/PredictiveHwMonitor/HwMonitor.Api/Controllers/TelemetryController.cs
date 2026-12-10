using HwMonitor.Api.Data;
using HwMonitor.Api.Services;
using HwMonitor.Contracts;
using HwMonitor.Api.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HwMonitor.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TelemetryController(
    MonitorDbContext db,
    IConfiguration config,
    IHubContext<TelemetryHub> hub,
    MlScoringService mlService) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Ingest(
        [FromBody] TelemetrySnapshot snapshot,
        CancellationToken ct)
    {
        var expectedKey = config["ApiSecurity:AgentKey"];
        if (!Request.Headers.TryGetValue("X-Agent-Key", out var providedKey) ||
            providedKey != expectedKey)
        {
            return Unauthorized("Invalid or missing X-Agent-Key header.");
        }

        var machine = await db.Machines
            .FirstOrDefaultAsync(m => m.MachineName == snapshot.MachineName, ct);

        if (machine is null)
        {
            machine = new Machine
            {
                MachineName = snapshot.MachineName,
                FirstSeenUtc = snapshot.TimestampUtc,
                LastSeenUtc = snapshot.TimestampUtc
            };
            db.Machines.Add(machine);
        }
        else
        {
            machine.LastSeenUtc = snapshot.TimestampUtc;
        }

        var record = new TelemetryRecord
        {
            Machine = machine,
            TimestampUtc = snapshot.TimestampUtc,
            CpuTemperatureC = snapshot.CpuTemperatureC,
            CpuLoadPercent = snapshot.CpuLoadPercent,
            CpuVoltageV = snapshot.CpuVoltageV,
            MemoryLoadPercent = snapshot.MemoryLoadPercent,
            StorageTemperatureC = snapshot.StorageTemperatureC,
            StorageHealthPercent = snapshot.StorageHealthPercent,
            FanRpm = snapshot.FanRpm
        };
        db.TelemetryRecords.Add(record);

        // Fast C# emergency guardrails
        if (snapshot.CpuTemperatureC is >= 90f)
        {
            db.HealthAlerts.Add(new HealthAlert
            {
                Machine = machine,
                TimestampUtc = snapshot.TimestampUtc,
                Severity = "Critical",
                Metric = "CpuTemperatureC",
                Message = $"CPU temperature reached {snapshot.CpuTemperatureC:0.0} C."
            });
        }

        await db.SaveChangesAsync(ct);

        // Pull the last 30 readings (oldest -> newest) for Python FFT + residual scoring
        var window = await db.TelemetryRecords
            .AsNoTracking()
            .Where(t => t.MachineId == machine.Id &&
                        t.CpuTemperatureC != null &&
                        t.CpuLoadPercent != null)
            .OrderByDescending(t => t.TimestampUtc)
            .Take(30)
            .Select(t => new { Temp = t.CpuTemperatureC!.Value, Load = t.CpuLoadPercent!.Value })
            .ToListAsync(ct);

        ThermalScoreResponse? mlScore = null;

        if (window.Count >= 10)
        {
            window.Reverse();

            var mlRequest = new ThermalWindowRequest(
                MachineName: machine.MachineName,
                SampleIntervalSec: 5.0,
                CpuTempsC: window.Select(x => x.Temp).ToList(),
                CpuLoadsPct: window.Select(x => x.Load).ToList());

            mlScore = await mlService.ScoreThermalAsync(mlRequest, ct);

            if (mlScore is { IsAnomalous: true })
            {
                var cooldownCutoff = DateTime.UtcNow.AddMinutes(-5);
                var recentlyAlerted = await db.HealthAlerts.AnyAsync(
                    a => a.MachineId == machine.Id &&
                         a.Metric == "ThermalAnomalyML" &&
                         a.TimestampUtc >= cooldownCutoff,
                    ct);

                if (!recentlyAlerted)
                {
                    db.HealthAlerts.Add(new HealthAlert
                    {
                        MachineId = machine.Id,
                        TimestampUtc = DateTime.UtcNow,
                        Severity = mlScore.AnomalyScore >= 0.85 ? "Critical" : "Warning",
                        Metric = "ThermalAnomalyML",
                        Message = $"ML thermal anomaly (score {mlScore.AnomalyScore:0.00}): " +
                                  $"residual +{mlScore.LatestResidualC:0.0} C, " +
                                  $"drift {mlScore.ThermalSlopeCPerMin:0.00} C/min, " +
                                  $"dominant freq {mlScore.DominantFreqHz:0.0000} Hz." +
                                  "AlertRaised"
                    });
                    await db.SaveChangesAsync(ct);
                }
            }
        }

        await hub.Clients.All.SendAsync("TelemetryReceived", new
        {
            Snapshot = snapshot,
            MlScore = mlScore
        }, ct);

        return Ok(new { record.Id, machine.MachineName, Status = "Stored", MlScore = mlScore });
    }

    [HttpGet("{machineName}/recent")]
    public async Task<IActionResult> GetRecent(
        string machineName,
        [FromQuery] int count = 50,
        CancellationToken ct = default)
    {
        var take = Math.Clamp(count, 1, 500);

        var readings = await db.TelemetryRecords
            .AsNoTracking()
            .Where(t => t.Machine.MachineName == machineName)
            .OrderByDescending(t => t.TimestampUtc)
            .Take(take)
            .Select(t => new TelemetrySnapshot(
                t.Machine.MachineName,
                t.TimestampUtc,
                t.CpuTemperatureC,
                t.CpuLoadPercent,
                t.CpuVoltageV,
                t.MemoryLoadPercent,
                t.StorageTemperatureC,
                t.StorageHealthPercent,
                t.FanRpm))
            .ToListAsync(ct);

        return Ok(readings);
    }

    [HttpGet("{machineName}/alerts")]
    public async Task<IActionResult> GetAlerts(string machineName, CancellationToken ct)
    {
        var alerts = await db.HealthAlerts
            .AsNoTracking()
            .Where(a => a.Machine.MachineName == machineName)
            .OrderByDescending(a => a.TimestampUtc)
            .Take(50)
            .Select(a => new
            {
                a.Id,
                a.TimestampUtc,
                a.Severity,
                a.Metric,
                a.Message,
                a.IsAcknowledged
            })
            .ToListAsync(ct);

        return Ok(alerts);
    }

    [HttpGet("overview")]
    public async Task<IActionResult> GetOverview(CancellationToken ct)
    {
        var machines = await db.Machines
            .AsNoTracking()
            .OrderByDescending(m => m.LastSeenUtc)
            .Select(m => new
            {
                m.MachineName,
                m.LastSeenUtc,
                Latest = m.TelemetryRecords
                    .OrderByDescending(t => t.TimestampUtc)
                    .Select(t => new
                    {
                        t.TimestampUtc,
                        t.CpuTemperatureC,
                        t.CpuLoadPercent,
                        t.MemoryLoadPercent,
                        t.StorageTemperatureC,
                        t.FanRpm
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var alerts = await db.HealthAlerts
            .AsNoTracking()
            .OrderByDescending(a => a.TimestampUtc)
            .Take(25)
            .Select(a => new
            {
                a.Id,
                MachineName = a.Machine.MachineName,
                a.TimestampUtc,
                a.Severity,
                a.Metric,
                a.Message,
                a.IsAcknowledged
            })
            .ToListAsync(ct);

        return Ok(new { machines, alerts });
    }

    [HttpPost("alerts/{id:long}/acknowledge")]
    public async Task<IActionResult> AcknowledgeAlert(long id, CancellationToken ct)
    {
        var alert = await db.HealthAlerts.FindAsync([id], ct);
        if (alert is null) return NotFound();

        alert.IsAcknowledged = true;
        await db.SaveChangesAsync(ct);
        return Ok(new { alert.Id, alert.IsAcknowledged });
    }
}