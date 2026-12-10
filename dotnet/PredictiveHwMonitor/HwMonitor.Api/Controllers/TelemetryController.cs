using HwMonitor.Api.Data;
using HwMonitor.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HwMonitor.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TelemetryController(MonitorDbContext db, IConfiguration config) : ControllerBase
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
            MemoryLoadPercent = snapshot.MemoryLoadPercent,
            StorageTemperatureC = snapshot.StorageTemperatureC
        };
        db.TelemetryRecords.Add(record);

        // Fast C# guardrails for immediate emergencies (ML handles gradual degradation later)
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

        if (snapshot.StorageTemperatureC is >= 60f)
        {
            db.HealthAlerts.Add(new HealthAlert
            {
                Machine = machine,
                TimestampUtc = snapshot.TimestampUtc,
                Severity = "Warning",
                Metric = "StorageTemperatureC",
                Message = $"Storage drive temperature reached {snapshot.StorageTemperatureC:0.0} C."
            });
        }

        await db.SaveChangesAsync(ct);

        return Ok(new { record.Id, machine.MachineName, Status = "Stored" });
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
                t.MemoryLoadPercent,
                t.StorageTemperatureC))
            .ToListAsync(ct);

        return Ok(readings);
    }
}