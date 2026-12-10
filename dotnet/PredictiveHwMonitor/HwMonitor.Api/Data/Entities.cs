namespace HwMonitor.Api.Data;

public class Machine
{
    public int Id { get; set; }
    public string MachineName { get; set; } = string.Empty;
    public DateTime FirstSeenUtc { get; set; }
    public DateTime LastSeenUtc { get; set; }

    public List<TelemetryRecord> TelemetryRecords { get; set; } = [];
    public List<HealthAlert> Alerts { get; set; } = [];
}

public class TelemetryRecord
{
    public long Id { get; set; }
    public int MachineId { get; set; }
    public DateTime TimestampUtc { get; set; }

    public float? CpuTemperatureC { get; set; }
    public float? CpuLoadPercent { get; set; }
    public float? MemoryLoadPercent { get; set; }
    public float? StorageTemperatureC { get; set; }
    public float? StorageHealthPercent { get; set; }
    public float? FanRpm { get; set; }
    public float? CpuVoltageV { get; set; }
    public Machine Machine { get; set; } = null!;
}

public class HealthAlert
{
    public long Id { get; set; }
    public int MachineId { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string Severity { get; set; } = "Warning"; // Warning | Critical
    public string Metric { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public bool IsAcknowledged { get; set; }

    public Machine Machine { get; set; } = null!;
}