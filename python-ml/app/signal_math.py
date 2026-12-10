import numpy as np
from scipy.fft import rfft, rfftfreq


def analyze_thermal_window(
    temps: list[float],
    loads: list[float],
    sample_interval_sec: float = 5.0,
) -> dict:
    t = np.asarray(temps, dtype=np.float64)
    l = np.asarray(loads, dtype=np.float64)
    n = len(t)

    if n < 10:
        return {
            "status": "insufficient_data",
            "anomaly_score": 0.0,
            "is_anomalous": False,
            "latest_residual_c": 0.0,
            "thermal_slope_c_per_min": 0.0,
            "dominant_freq_hz": 0.0,
        }

    # 1. Ordinary Least Squares: expected temp given CPU load
    if np.std(l) > 1e-3:
        alpha, beta = np.polyfit(l, t, 1)
        expected_temp = alpha * l + beta
    else:
        expected_temp = np.full_like(t, np.median(t))

    residuals = t - expected_temp
    latest_residual = float(residuals[-1])

    # 2. Robust Modified Z-Score (Median Absolute Deviation)
    median_r = float(np.median(residuals))
    mad = float(np.median(np.abs(residuals - median_r)))
    scale = 1.4826 * mad if mad > 1e-6 else max(float(np.std(residuals)), 0.5)
    modified_z = abs(latest_residual - median_r) / scale

    # 3. Thermal drift slope (degrees C per minute)
    time_mins = (np.arange(n, dtype=np.float64) * sample_interval_sec) / 60.0
    slope_c_per_min = float(np.polyfit(time_mins, residuals, 1)[0])

    # 4. Frequency-domain cycle detection via SciPy rFFT
    detrended = t - np.mean(t)
    spectrum = np.abs(rfft(detrended))
    freqs = rfftfreq(n, d=sample_interval_sec)

    if len(spectrum) > 1:
        dominant_idx = int(np.argmax(spectrum[1:]) + 1)
        dominant_freq_hz = float(freqs[dominant_idx])
    else:
        dominant_freq_hz = 0.0

    # Combine Z-score and positive drift into a 0..1 risk score
    drift_penalty = max(0.0, slope_c_per_min) * 0.4
    anomaly_score = float(min(1.0, (modified_z / 5.0) + drift_penalty))

    return {
        "status": "ok",
        "anomaly_score": round(anomaly_score, 4),
        "is_anomalous": anomaly_score >= 0.70,
        "latest_residual_c": round(latest_residual, 2),
        "thermal_slope_c_per_min": round(slope_c_per_min, 3),
        "dominant_freq_hz": round(dominant_freq_hz, 5),
    }