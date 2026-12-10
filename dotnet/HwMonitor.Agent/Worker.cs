using HwMonitor.Contracts;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;
using System.Net.Http.Json;

namespace HwMonitor.Agent;

public class Worker(ILogger<Worker> logger, IHttpClientFactory httpClientFactory) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var computer = new Computer
        {
            IsCpuEnabled = true,
            IsMemoryEnabled = true,
            IsStorageEnabled = true
        };

        if (!PawnIo.IsInstalled)
        {
            logger.LogWarning(
                "PawnIO driver is not installed. CPU temperature and fan sensors may report null. " +
                "Install with: winget install -e --id namazso.PawnIO");
        }

        computer.Open();

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var snapshot = ReadSensors(computer);

                try
                {
                    var client = httpClientFactory.CreateClient("TelemetryApi");
                    var response = await client.PostAsJsonAsync(
                        "/api/telemetry", snapshot, stoppingToken);

                    if (response.IsSuccessStatusCode)
                    {
                        logger.LogInformation(
                            "Sent [{Machine}] CPU: {Temp} C ({Load}%) | RAM: {Ram}% | Disk: {DiskTemp} C",
                            snapshot.MachineName,
                            snapshot.CpuTemperatureC?.ToString("0.0") ?? "N/A",
                            snapshot.CpuLoadPercent?.ToString("0.0") ?? "N/A",
                            snapshot.MemoryLoadPercent?.ToString("0.0") ?? "N/A",
                            snapshot.StorageTemperatureC?.ToString("0.0") ?? "N/A");
                    }
                    else
                    {
                        logger.LogWarning("API rejected telemetry with status {Status}", response.StatusCode);
                    }
                }
                catch (HttpRequestException ex)
                {
                    logger.LogWarning("API unreachable ({Message}). Will retry in 5s.", ex.Message);
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
        finally
        {
            computer.Close();
        }
    }

    private static TelemetrySnapshot ReadSensors(Computer computer)
    {
        float? cpuTemp = null, cpuLoad = null, cpuVoltage = null;
        float? ramLoad = null, diskTemp = null, diskHealth = null, fanRpm = null;

        foreach (var hardware in computer.Hardware)
        {
            hardware.Update();
            var sensors = new List<ISensor>(hardware.Sensors);

            foreach (var sub in hardware.SubHardware)
            {
                sub.Update();
                sensors.AddRange(sub.Sensors);
            }

            foreach (var sensor in sensors)
            {
                if (!sensor.Value.HasValue) continue;

                switch (hardware.HardwareType)
                {
                    case HardwareType.Cpu:
                        if (sensor.SensorType == SensorType.Temperature && cpuTemp is null)
                            cpuTemp = sensor.Value;
                        else if (sensor.SensorType == SensorType.Load && sensor.Name.Contains("Total"))
                            cpuLoad = sensor.Value;
                        else if (sensor.SensorType == SensorType.Voltage && cpuVoltage is null)
                            cpuVoltage = sensor.Value;
                        break;

                    case HardwareType.Memory:
                        if (sensor.SensorType == SensorType.Load && sensor.Name == "Memory")
                            ramLoad = sensor.Value;
                        break;

                    case HardwareType.Storage:
                        if (sensor.SensorType == SensorType.Temperature && diskTemp is null)
                            diskTemp = sensor.Value;
                        else if (sensor.SensorType == SensorType.Level &&
                                 (sensor.Name.Contains("Life") || sensor.Name.Contains("Spare")) &&
                                 diskHealth is null)
                            diskHealth = sensor.Value;
                        break;

                    case HardwareType.Motherboard:
                    case HardwareType.Cooler:
                        if (sensor.SensorType == SensorType.Fan && sensor.Value > 0 && fanRpm is null)
                            fanRpm = sensor.Value;
                        break;
                }
            }
        }

        return new TelemetrySnapshot(
            Environment.MachineName,
            DateTime.UtcNow,
            cpuTemp,
            cpuLoad,
            cpuVoltage,
            ramLoad,
            diskTemp,
            diskHealth,
            fanRpm);
    }

}