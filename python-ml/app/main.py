from fastapi import FastAPI
from pydantic import BaseModel, Field
from app.signal_math import analyze_thermal_window

app = FastAPI(title="Predictive Hardware Monitor - ML Engine", version="0.1.0")


class ThermalWindowRequest(BaseModel):
    machine_name: str
    sample_interval_sec: float = Field(default=5.0, gt=0)
    cpu_temps_c: list[float]
    cpu_loads_pct: list[float]


@app.get("/health")
def health():
    return {"status": "healthy"}


@app.post("/score/thermal")
def score_thermal(payload: ThermalWindowRequest):
    result = analyze_thermal_window(
        temps=payload.cpu_temps_c,
        loads=payload.cpu_loads_pct,
        sample_interval_sec=payload.sample_interval_sec,
    )
    return {"machine_name": payload.machine_name, **result}