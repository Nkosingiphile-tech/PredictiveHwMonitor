namespace HwMonitor.Contracts;

public sealed record TelemetrySnapshot(
    string MachineName,
    DateTime TimestampUtc,
    float? CpuTemperatureC,
    float? CpuLoadPercent,
    float? CpuVoltageV,
    float? MemoryLoadPercent,
    float? StorageTemperatureC,
    float? StorageHealthPercent,
    float? FanRpm
);