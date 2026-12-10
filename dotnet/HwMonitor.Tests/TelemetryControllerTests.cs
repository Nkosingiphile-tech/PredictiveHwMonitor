using System.Text.Json;
using HwMonitor.Api.Controllers;
using HwMonitor.Api.Data;
using HwMonitor.Api.Hubs;
using HwMonitor.Api.Services;
using HwMonitor.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace HwMonitor.Tests;

public class TelemetryControllerTests
{
    private static TelemetryController CreateController(
        MonitorDbContext db,
        string? agentKeyHeader = "test-key")
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ApiSecurity:AgentKey"] = "test-key"
            })
            .Build();

        var mlService = new MlScoringService(
            new HttpClient { BaseAddress = new Uri("http://localhost:8000") },
            NullLogger<MlScoringService>.Instance);

        var hub = Substitute.For<IHubContext<TelemetryHub>>();

        var controller = new TelemetryController(db, config, hub, mlService)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        if (agentKeyHeader is not null)
            controller.Request.Headers["X-Agent-Key"] = agentKeyHeader;

        return controller;
    }

    private static MonitorDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<MonitorDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new MonitorDbContext(options);
    }

    [Fact]
    public async Task Ingest_RejectsMissingOrInvalidApiKey()
    {
        await using var db = CreateInMemoryDb();
        var controller = CreateController(db, agentKeyHeader: "wrong-key");

        var snapshot = new TelemetrySnapshot(
            "TEST-PC", DateTime.UtcNow, 50f, 20f, 1.1f, 60f, 35f, 99f, 1500f);

        var result = await controller.Ingest(snapshot, CancellationToken.None);

        Assert.IsType<UnauthorizedObjectResult>(result);
        Assert.Empty(db.TelemetryRecords);
    }

    [Fact]
    public async Task Ingest_RaisesCriticalAlert_WhenCpuReaches90C()
    {
        await using var db = CreateInMemoryDb();
        var controller = CreateController(db);

        var snapshot = new TelemetrySnapshot(
            "HOT-PC", DateTime.UtcNow, 92.5f, 45f, 1.25f, 70f, 40f, 95f, 0f);

        var result = await controller.Ingest(snapshot, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var alert = await db.HealthAlerts.SingleAsync();
        Assert.Equal("Critical", alert.Severity);
        Assert.Equal("CpuTemperatureC", alert.Metric);
    }

    [Fact]
    public void DiskSmartRequest_SerializesToPythonSnakeCase()
    {
        var req = new DiskSmartRequest(
            MachineName: "LAB-PC-04",
            DriveSerial: "SN123",
            Smart5Raw: 12,
            Smart197Raw: 4);

        var json = JsonSerializer.Serialize(req);

        Assert.Contains("\"machine_name\":\"LAB-PC-04\"", json);
        Assert.Contains("\"smart_5_raw\":12", json);
        Assert.Contains("\"smart_197_raw\":4", json);
    }
}