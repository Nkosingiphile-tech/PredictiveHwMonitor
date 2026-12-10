using System.Text.Json.Serialization;

namespace HwMonitor.Contracts;

public sealed record ThermalWindowRequest(
    [property: JsonPropertyName("machine_name")] string MachineName,
    [property: JsonPropertyName("sample_interval_sec")] double SampleIntervalSec,
    [property: JsonPropertyName("cpu_temps_c")] List<float> CpuTempsC,
    [property: JsonPropertyName("cpu_loads_pct")] List<float> CpuLoadsPct
);

public sealed record ThermalScoreResponse(
    [property: JsonPropertyName("machine_name")] string MachineName,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("anomaly_score")] double AnomalyScore,
    [property: JsonPropertyName("is_anomalous")] bool IsAnomalous,
    [property: JsonPropertyName("latest_residual_c")] double LatestResidualC,
    [property: JsonPropertyName("thermal_slope_c_per_min")] double ThermalSlopeCPerMin,
    [property: JsonPropertyName("dominant_freq_hz")] double DominantFreqHz
);