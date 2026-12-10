import os
import joblib
import numpy as np
from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, Field
from app.signal_math import analyze_thermal_window

app = FastAPI(title="Predictive Hardware Monitor - ML Engine", version="0.2.0")

MODEL_PATH = os.path.join("app", "models", "disk_lgbm.joblib")
disk_bundle = joblib.load(MODEL_PATH) if os.path.exists(MODEL_PATH) else None


class ThermalWindowRequest(BaseModel):
    machine_name: str
    sample_interval_sec: float = Field(default=5.0, gt=0)
    cpu_temps_c: list[float]
    cpu_loads_pct: list[float]


class DiskSmartRequest(BaseModel):
    machine_name: str
    drive_serial: str = "UNKNOWN"
    smart_5_raw: float = 0.0
    smart_9_raw: float = 0.0
    smart_187_raw: float = 0.0
    smart_188_raw: float = 0.0
    smart_194_raw: float = 35.0
    smart_197_raw: float = 0.0
    smart_198_raw: float = 0.0
    smart_5_raw_delta7: float = 0.0
    smart_187_raw_delta7: float = 0.0
    smart_188_raw_delta7: float = 0.0
    smart_197_raw_delta7: float = 0.0
    smart_198_raw_delta7: float = 0.0


@app.get("/health")
def health():
    return {
        "status": "healthy",
        "disk_model_loaded": disk_bundle is not None,
        "disk_model_metrics": disk_bundle["metrics"] if disk_bundle else None,
    }


@app.post("/score/thermal")
def score_thermal(payload: ThermalWindowRequest):
    result = analyze_thermal_window(
        temps=payload.cpu_temps_c,
        loads=payload.cpu_loads_pct,
        sample_interval_sec=payload.sample_interval_sec,
    )
    return {"machine_name": payload.machine_name, **result}


@app.post("/score/disk")
def score_disk(payload: DiskSmartRequest):
    if disk_bundle is None:
        raise HTTPException(
            status_code=503,
            detail="Disk failure model not trained yet. Run training/train_smart_lgbm.py.",
        )

    model = disk_bundle["model"]
    feature_cols: list[str] = disk_bundle["feature_cols"]
    data = payload.model_dump()
    x = np.array([[float(data[col]) for col in feature_cols]], dtype=np.float32)

    prob = float(model.predict_proba(x)[0, 1])

    # TreeSHAP contributions (last element is the bias/base log-odds)
    shap_vals = model.booster_.predict(x, pred_contrib=True)[0][:-1]
    drivers = sorted(
        [
            {"feature": col, "impact": round(float(val), 4)}
            for col, val in zip(feature_cols, shap_vals)
            if val > 0.05
        ],
        key=lambda item: item["impact"],
        reverse=True,
    )[:3]

    risk_tier = "Critical" if prob >= 0.55 else "Warning" if prob >= 0.20 else "Healthy"

    return {
        "machine_name": payload.machine_name,
        "drive_serial": payload.drive_serial,
        "failure_probability_14d": round(prob, 4),
        "risk_tier": risk_tier,
        "top_risk_drivers": drivers,
    }