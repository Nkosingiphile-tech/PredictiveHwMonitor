# Predictive Hardware Failure & Telemetry Monitor
[![CI](https://github.com/YOUR-USERNAME/YOUR-REPO/actions/workflows/ci.yml/badge.svg)](https://github.com/YOUR-USERNAME/YOUR-REPO/actions/workflows/ci.yml)
A distributed hardware observability and predictive maintenance platform built with **.NET 10 (C#)** and **Python**. Lightweight Windows agents stream live CPU, memory, fan, and storage telemetry to an ASP.NET Core backend, while a Python microservice runs signal processing and gradient-boosted machine learning to detect cooling degradation and forecast disk failures before downtime occurs.

<!-- Uncomment once you record a 15-second screen capture of the live dashboard -->
<!-- ![Live Fleet Monitor Dashboard](docs/demo.gif) -->

---

## System Architecture

```mermaid
flowchart LR
    A[Windows Agent<br/>.NET 10 + LibreHardwareMonitor] -->|POST /api/telemetry<br/>Every 5s + API Key| B[ASP.NET Core 10 API<br/>EF Core + Polly Resilience]
    B -->|Persist Telemetry & Alerts| C[(SQL Server)]
    B -->|POST /score/thermal<br/>POST /score/disk| D[Python ML Engine<br/>FastAPI + SciPy + LightGBM]
    D -->|Anomaly Score, FFT Peak,<br/>14-Day Failure Prob + TreeSHAP| B
    B -->|SignalR WebSockets<br/>TelemetryReceived & AlertRaised| E[Live Fleet Ops Dashboard<br/>HTML + Chart.js]
```

### Tech Stack

| Component | Technology | Role |
| :--- | :--- | :--- |
| **Telemetry Agent** | `.NET 10` Worker Service, `LibreHardwareMonitorLib` 0.9.6, PawnIO | Reads live CPU temp/load/voltage, RAM, fan RPM, and storage health every 5 seconds. |
| **Core Backend** | `ASP.NET Core 10`, Entity Framework Core, SignalR, `Microsoft.Extensions.Http.Resilience` | Authenticates agents, persists time-series records, enforces alert cooldowns, applies circuit-breaker resilience on ML calls, and streams updates. |
| **ML & Math Service** | `Python 3.12+`, FastAPI, SciPy, NumPy, LightGBM, scikit-learn | Runs real-time thermal residual/FFT anomaly scoring and explainable 14-day disk failure prediction. |
| **Database** | SQL Server (LocalDB for dev / SQL Server 2022 in Docker) | Indexed time-series storage (`MachineId`, `TimestampUtc`) and alert audit trail. |
| **Dashboard** | SignalR JS Client + Chart.js | Real-time fleet cards, live dual-axis telemetry charts, FFT/residual readouts, and alert acknowledgement. |

---

## Applied Math & Machine Learning Engines

### 1. Thermal & Cooling Degradation Detector (`/score/thermal`)
Instead of relying only on static temperature thresholds, the service models the machine's dynamic thermal response over a sliding 30-sample window:
* **Load-Adjusted Residuals (OLS):** Fits a linear baseline ($T \approx \alpha \cdot \text{Load} + \beta$) and evaluates the residual $r_t = T_t - \hat{T}_t$ so heavy workloads do not cause false alarms while failing cooling stands out immediately.
* **Robust Anomaly Scoring:** Uses a **Modified Z-Score** backed by Median Absolute Deviation (MAD) so transient spikes cannot skew the baseline.
* **Thermal Drift & Frequency Analysis:** Measures the residual drift rate (°C/min) and applies a real **Fast Fourier Transform (`scipy.fft.rfft`)** to detrended temperatures to extract dominant workload oscillation frequencies.

### 2. 14-Day S.M.A.R.T. Disk Failure Classifier (`/score/disk`)
A supervised **LightGBM** classifier trained on real-world **Backblaze Drive Stats** telemetry to predict whether a drive will fail within the next 14 days.
* **Feature Engineering:** Combines raw S.M.A.R.T. wear counters (`SMART 5`, `9`, `187`, `188`, `194`, `197`, `198`) with **7-day rolling deltas** per drive to capture active degradation rate rather than static lifetime totals.
* **Leakage-Free Validation:** Split chronologically (first 75% of dates for training, final 25% for holdout testing) across **45 daily Backblaze snapshots** (211,877 daily rows covering 155 failing drives and 4,760 healthy drives).
* **Explainability (TreeSHAP):** Uses LightGBM's `pred_contrib=True` at inference time to return the top S.M.A.R.T. attributes driving each drive's risk score directly inside SQL Server alerts.

#### Holdout Evaluation Metrics (Chronological Test Split)

| Metric | Result | Context |
| :--- | :--- | :--- |
| **Test Set Size** | `56,577` rows (`248` positive) | `0.44%` positive base rate (extreme class imbalance) |
| **ROC-AUC** | **`0.7802`** | Strong ranking separation across healthy vs. failing drives |
| **PR-AUC** | **`0.1562`** | **~35× lift** over random baseline (`0.0044`) |
| **Recall @ 1% FPR** | **`52.02%`** | Catches over half of imminent failures while keeping false alerts ≤ 1% |

![14-Day Disk Failure Precision-Recall Curve](python-ml/notebooks/disk_pr_curve.png)

---

## Repository Structure

```text
predictive-hw-monitor/
├── docker-compose.yml              # One-command SQL Server + Python ML + ASP.NET Core API
├── README.md
├── dotnet/
│   ├── PredictiveHwMonitor.sln
│   ├── HwMonitor.Contracts/        # Shared telemetry & ML DTOs (PascalCase <-> snake_case)
│   ├── HwMonitor.Agent/            # Windows hardware collector Worker Service
│   ├── HwMonitor.Api/              # Ingestion API, EF Core DbContext, SignalR Hub, wwwroot UI
│   └── HwMonitor.Tests/            # xUnit tests (EF InMemory + NSubstitute)
└── python-ml/
    ├── Dockerfile
    ├── requirements.txt
    ├── app/
    │   ├── main.py                 # FastAPI endpoints (/health, /score/thermal, /score/disk)
    │   ├── signal_math.py          # OLS residuals, MAD Modified Z-Score, SciPy rFFT
    │   └── models/                 # Trained LightGBM artifact (disk_lgbm.joblib)
    ├── training/
    │   └── train_smart_lgbm.py     # Backblaze ETL, 7-day delta features, PR-AUC evaluation
    ├── notebooks/
    │   └── disk_pr_curve.png       # Generated Precision-Recall plot
    └── tests/
        └── test_signal_math.py     # Pytest unit tests for thermal anomaly math
```

---

## Quick Start (Docker Compose)

Run SQL Server, the Python ML engine, and the ASP.NET Core API + Dashboard with one command:

```bash
docker compose up --build
```

Once the containers are healthy:
* **Live Fleet Dashboard:** [http://localhost:5147](http://localhost:5147)
* **Python ML OpenAPI Docs:** [http://localhost:8000/docs](http://localhost:8000/docs)

---

## Local Development Setup (Windows)

### Prerequisites
* **.NET 10 SDK** & **Visual Studio** (with SQL Server LocalDB)
* **Python 3.12+**
* **PawnIO driver** (required by `LibreHardwareMonitorLib` 0.9.6+ for CPU temperature and fan sensors):
  ```powershell
  winget install -e --id namazso.PawnIO
  ```

### 1. Start the Python ML Microservice
```powershell
cd python-ml
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
uvicorn app.main:app --reload --port 8000
```

### 2. Apply Migrations & Launch .NET Services
1. Open `dotnet/PredictiveHwMonitor.sln` in Visual Studio (**Run as Administrator** for full hardware sensor access).
2. In **Package Manager Console** (Default project: `HwMonitor.Api`), run:
   ```powershell
   Update-Database -Project HwMonitor.Api -StartupProject HwMonitor.Api
   ```
3. Set **Multiple startup projects** to start both `HwMonitor.Api` and `HwMonitor.Agent`, then press **F5**.
4. Open [http://localhost:5147](http://localhost:5147) to watch live hardware telemetry stream over SignalR.

---

## Testing & Live Fault Simulation

### Run Automated Tests
```powershell
# C# unit tests (API key auth, critical alert guardrails, JSON contract mapping)
cd dotnet
dotnet test

# Python math tests (baseline calibration & thermal drift detection)
cd ..\python-ml
pytest
```

### Simulate a Cooling Fan Failure (Triggers `/score/thermal` + SignalR Alert)
Open the dashboard at `http://localhost:5147`, then run this in PowerShell to replay 15 healthy readings followed by a cooling failure ramp while CPU load stays flat:

```powershell
$headers = @{ "X-Agent-Key" = "dev-local-agent-key-change-in-prod" }
$baseTime = (Get-Date).ToUniversalTime().AddMinutes(-3)

for ($i = 0; $i -lt 25; $i++) {
    $load = 20.0 + (($i % 3) * 1.5)
    $temp = if ($i -lt 15) { 49.0 + (($i % 3) * 0.6) } else { 52.0 + (($i - 14) * 3.0) }

    $body = @{
        machineName          = "SIM-FAN-FAIL-01"
        timestampUtc         = $baseTime.AddSeconds($i * 5).ToString("o")
        cpuTemperatureC      = $temp
        cpuLoadPercent       = $load
        cpuVoltageV          = 1.15
        memoryLoadPercent    = 55.0
        storageTemperatureC  = 38.0
        storageHealthPercent = 98.0
        fanRpm               = if ($i -lt 15) { 1800 } else { 0 }
    } | ConvertTo-Json

    Invoke-RestMethod -Uri "http://localhost:5147/api/telemetry" `
        -Method Post -Headers $headers -ContentType "application/json" -Body $body | Out-Null
}
```

### Simulate a Degrading Hard Drive (Triggers `/score/disk` + TreeSHAP Alert)

```powershell
$headers = @{ "X-Agent-Key" = "dev-local-agent-key-change-in-prod" }
$payload = @{
    machine_name         = "LAB-PC-04"
    drive_serial         = "ST4000DM000-TEST"
    smart_5_raw          = 48
    smart_9_raw          = 26400
    smart_187_raw        = 6
    smart_188_raw        = 2
    smart_194_raw        = 44
    smart_197_raw        = 12
    smart_198_raw        = 4
    smart_5_raw_delta7   = 16
    smart_187_raw_delta7 = 4
    smart_188_raw_delta7 = 1
    smart_197_raw_delta7 = 8
    smart_198_raw_delta7 = 2
} | ConvertTo-Json

Invoke-RestMethod -Uri "http://localhost:5147/api/diskhealth/score" `
    -Method Post -Headers $headers -ContentType "application/json" -Body $payload
```

---

## Core API Endpoints

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `POST` | `/api/telemetry` | Ingests a hardware snapshot (`X-Agent-Key` required), runs thermal ML scoring, persists records/alerts, and broadcasts via SignalR. |
| `POST` | `/api/diskhealth/score` | Scores drive S.M.A.R.T. metrics via LightGBM (`X-Agent-Key` required) and raises explainable TreeSHAP alerts. |
| `GET` | `/api/telemetry/overview` | Returns all tracked machines with latest readings and the 25 most recent alerts. |
| `GET` | `/api/telemetry/{machineName}/recent` | Returns recent telemetry history for a specific machine. |
| `GET` | `/api/telemetry/{machineName}/alerts` | Returns alert history for a specific machine. |
| `POST` | `/api/telemetry/alerts/{id}/acknowledge` | Marks a persisted hardware or ML alert as acknowledged. |
| `WS` | `/hubs/telemetry` | SignalR hub broadcasting `TelemetryReceived`, `DiskScored`, and `AlertRaised` events. |