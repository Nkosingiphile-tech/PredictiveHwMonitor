using System.Text.Json.Serialization;

namespace HwMonitor.Contracts;

public sealed record DiskSmartRequest(
    [property: JsonPropertyName("machine_name")] string MachineName,
    [property: JsonPropertyName("drive_serial")] string DriveSerial,
    [property: JsonPropertyName("smart_5_raw")] double Smart5Raw = 0,
    [property: JsonPropertyName("smart_9_raw")] double Smart9Raw = 0,
    [property: JsonPropertyName("smart_187_raw")] double Smart187Raw = 0,
    [property: JsonPropertyName("smart_188_raw")] double Smart188Raw = 0,
    [property: JsonPropertyName("smart_194_raw")] double Smart194Raw = 35,
    [property: JsonPropertyName("smart_197_raw")] double Smart197Raw = 0,
    [property: JsonPropertyName("smart_198_raw")] double Smart198Raw = 0,
    [property: JsonPropertyName("smart_5_raw_delta7")] double Smart5Delta7 = 0,
    [property: JsonPropertyName("smart_187_raw_delta7")] double Smart187Delta7 = 0,
    [property: JsonPropertyName("smart_188_raw_delta7")] double Smart188Delta7 = 0,
    [property: JsonPropertyName("smart_197_raw_delta7")] double Smart197Delta7 = 0,
    [property: JsonPropertyName("smart_198_raw_delta7")] double Smart198Delta7 = 0
);

public sealed record RiskDriver(
    [property: JsonPropertyName("feature")] string Feature,
    [property: JsonPropertyName("impact")] double Impact
);

public sealed record DiskScoreResponse(
    [property: JsonPropertyName("machine_name")] string MachineName,
    [property: JsonPropertyName("drive_serial")] string DriveSerial,
    [property: JsonPropertyName("failure_probability_14d")] double FailureProbability14d,
    [property: JsonPropertyName("risk_tier")] string RiskTier,
    [property: JsonPropertyName("top_risk_drivers")] List<RiskDriver> TopRiskDrivers
);