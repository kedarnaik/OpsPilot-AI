# WarehouseOps AI (Day 1 foundation)

Local-first demo: ASP.NET Core + PostgreSQL (+ later Python/Ollama). Not a real WMS. Currently **DEMO MODE** transport data.

## Prerequisites
Local PostgreSQL (tested with 18) on localhost:5432. One-time setup, as the `postgres` admin:
```powershell
psql -h localhost -U postgres -c "CREATE ROLE warehouseops LOGIN PASSWORD 'CHOOSE_A_PASSWORD';" -c "CREATE DATABASE warehouseops OWNER warehouseops;"
```

## Anomaly service (Python, start this first)
```powershell
cd python-ai
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\.venv\Scripts\python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000
```
Python tests: `.\.venv\Scripts\python.exe -m pytest` (from `python-ai`). The dashboard still runs if this service is down; anomaly status then shows "Unavailable".

## Run (Windows, PowerShell)
```powershell
cd warehouseops-ai
copy .env.example .env      # then put your password in ConnectionStrings__Default
Get-Content .env | ? { $_ -match '^ConnectionStrings__Default=' } | % { $env:ConnectionStrings__Default = $_.Split('=',2)[1] }
dotnet run --project src/WarehouseOps.Web --no-launch-profile
```
The app applies migrations and seeds on startup. Open http://localhost:5080/api/health and http://localhost:5080/swagger (Development only: set `ASPNETCORE_ENVIRONMENT=Development`).

Optional: `compose.yaml` starts a Docker PostgreSQL instead (port 5433); adjust the connection string accordingly.

### Using the dashboard
- Overview: http://localhost:5080/  ·  Equipment and charts: http://localhost:5080/Equipment
- On the Equipment page choose a scenario (Normal / Warning / Fault) for the selected asset; readings change within about 5 s.
- Switch the generator off with `Telemetry__GeneratorEnabled=false` to see the STALE indicator.

Tests: `dotnet test`
