using HwMonitor.Contracts;
using LibreHardwareMonitor.Hardware;

namespace HwMonitor.Agent;

public class Worker(ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var computer = new Computer
        {
            IsCpuEnabled = true,
            IsMemoryEnabled = true,
            IsStorageEnabled = true
        };

        computer.Open();

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var snapshot = ReadSensors(computer);
                logger.LogInformation(
                    "[{Machine}] CPU: {Temp} C ({Load}%) | RAM: {Ram}% | Disk: {DiskTemp} C",
                    snapshot.MachineName,
                    snapshot.CpuTemperatureC?.ToString("0.0") ?? "N/A",
                    snapshot.CpuLoadPercent?.ToString("0.0") ?? "N/A",
                    snapshot.MemoryLoadPercent?.ToString("0.0") ?? "N/A",
                    snapshot.StorageTemperatureC?.ToString("0.0") ?? "N/A");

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
        float? cpuTemp = null, cpuLoad = null, ramLoad = null, diskTemp = null;

        foreach (var hardware in computer.Hardware)
        {
            hardware.Update();
            foreach (var sub in hardware.SubHardware)
                sub.Update();

            foreach (var sensor in hardware.Sensors)
            {
                if (hardware.HardwareType == HardwareType.Cpu)
                {
                    if (sensor.SensorType == SensorType.Temperature && cpuTemp is null && sensor.Value.HasValue)
                        cpuTemp = sensor.Value;
                    else if (sensor.SensorType == SensorType.Load && sensor.Name.Contains("Total") && sensor.Value.HasValue)
                        cpuLoad = sensor.Value;
                }
                else if (hardware.HardwareType == HardwareType.Memory && sensor.SensorType == SensorType.Load && sensor.Name == "Memory")
                {
                    ramLoad = sensor.Value;
                }
                else if (hardware.HardwareType == HardwareType.Storage && sensor.SensorType == SensorType.Temperature && diskTemp is null && sensor.Value.HasValue)
                {
                    diskTemp = sensor.Value;
                }
            }
        }

        return new TelemetrySnapshot(
            Environment.MachineName,
            DateTime.UtcNow,
            cpuTemp,
            cpuLoad,
            ramLoad,
            diskTemp);
    }
}