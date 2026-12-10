from app.signal_math import analyze_thermal_window


def test_steady_baseline_is_not_anomalous():
    temps = [50.0, 50.5, 51.0, 50.2, 49.8] * 4
    loads = [20.0, 22.0, 24.0, 21.0, 19.0] * 4

    result = analyze_thermal_window(temps, loads, sample_interval_sec=5.0)

    assert result["status"] == "ok"
    assert result["is_anomalous"] is False
    assert result["anomaly_score"] < 0.5


def test_fan_failure_ramp_triggers_anomaly():
    temps = [50.0] * 14 + [56.0, 60.0, 65.0, 70.0, 75.0, 81.0]
    loads = [20.0, 21.0] * 10

    result = analyze_thermal_window(temps, loads, sample_interval_sec=5.0)

    assert result["is_anomalous"] is True
    assert result["thermal_slope_c_per_min"] > 0