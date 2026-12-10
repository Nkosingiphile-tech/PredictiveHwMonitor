namespace HwMonitor.Contracts;

public sealed record TelemetrySnapshot(
    string MachineName,
    DateTime TimestampUtc,
    float? CpuTemperatureC,
    float? CpuLoadPercent,
    float? MemoryLoadPercent,
    float? StorageTemperatureC
);