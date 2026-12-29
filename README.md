# OpsPilot AI

![Walkthrough: a healthy fleet, then AMR-004 turns abnormal, anomalies appear with their reasons, and an incident is acknowledged, investigated and commented on](docs/media/product-overview.gif)

*Synthetic data, DEMO MODE transport, running locally. Waits are shortened. The optional local AI assistant is not shown.*
Run it yourself with the steps under "Try it".

A local-first portfolio demo: an operations dashboard for a small fleet of simulated warehouse vehicles, with telemetry,
explainable anomaly detection, an incident workflow, and a read-only AI copilot that answers only from stored evidence.

> **This is a demo, not a WMS/WES and not a copy of any vendor's platform.** All telemetry is synthetic. Transport data is
> shown as **DEMO MODE** because a live openTCS kernel was not connected (see [docs/openTCS-integration.md](docs/openTCS-integration.md)).

```
 Browser -> ASP.NET Core (dashboard + API) -> PostgreSQL
                     |-> transport adapter (Demo now; openTCS adapter written, not run live)
                     |-> Python FastAPI -> anomaly rules
                                        -> Ollama (local llama3.2:3b) -> evidence-limited answers
```
Details: [docs/architecture.md](docs/architecture.md).

## Screens
| Screen | What it shows |
|---|---|
| Overview | KPIs, schematic map, vehicle status, transport tasks, activity feed |
| Equipment | Live readings, 4 charts, scenario control (synthetic data only), anomaly list with explanations |
| Incidents | Lifecycle OPEN, ACKNOWLEDGED, INVESTIGATING, RESOLVED, CLOSED; timeline, evidence, comments |
| AI Assistant | Ask about an incident, one vehicle or the fleet; answers cite retrieved records |

## Fault Replay
One of five warehouse vehicles is developing a fault. Can you find it? Fault Replay is a 60-second recording of simulated
readings that you can play, pause, look back through and investigate in the browser. It needs no database, model or login.
```powershell
cd replay
node build.mjs                                                     # Node 24; copies the page to replay/.preview
python -m http.server 8080 --bind 127.0.0.1 --directory .preview   # Ctrl+C stops it
```
Open **http://127.0.0.1:8080/OpsPilot-AI/**. It is a browser copy of the alert and incident rules, tested against the same
expected results as the C# and Python code. What it leaves out: [docs/replay.md](docs/replay.md).

## Prerequisites (Windows)
- .NET 10 SDK, Python 3.10+, PostgreSQL 16+ (tested with 18), [Ollama](https://ollama.com) (tested with 0.23).
- About 3 GB of free RAM and a few GB of disk for the model. **Plug the laptop into power and close heavy apps before using the AI**: it runs on the CPU.

## One-time setup
```powershell
# 1. Database (run as the postgres admin; choose your own password)
psql -h localhost -U postgres -c "CREATE ROLE warehouseops LOGIN PASSWORD 'CHOOSE_A_PASSWORD';" -c "CREATE DATABASE warehouseops OWNER warehouseops;"

# 2. Configuration (never commit .env)
copy .env.example .env      # edit the password inside ConnectionStrings__Default

# 3. Python environment
cd python-ai
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
cd ..

# 4. Local model (about 2 GB download)
ollama pull llama3.2:3b
```
Optional: `compose.yaml` starts PostgreSQL in Docker on port 5433 instead; adjust the connection string.

## Start everything (three terminals, or background processes)
```powershell
# Terminal 1: Python service (anomaly detection + copilot), localhost only
cd python-ai
.\.venv\Scripts\python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000

# Terminal 2: web app (applies migrations and seeds on startup; never deletes data)
Get-Content .env | ? { $_ -match '^ConnectionStrings__Default=' } | % { $env:ConnectionStrings__Default = $_.Split('=',2)[1] }
$env:ASPNETCORE_ENVIRONMENT = "Development"     # enables Swagger and the demo scenario routes
dotnet run --project src/OpsPilot.Web --no-launch-profile
```
Ollama runs as its own background app. Open **http://localhost:5080/** (Swagger: http://localhost:5080/swagger).
Check http://localhost:5080/api/health: it reports database, transport mode, anomaly detector and copilot status.

## Try it
1. Overview is healthy; telemetry arrives every 5 s.
2. `POST /api/demo/scenarios/abnormal-vehicle/run` (or the scenario control on the Equipment page) makes AMR-004 abnormal.
3. Within about 15 s an anomaly with an explanation and an incident appear. Acknowledge and investigate it on the Incidents screen.
4. Click **Ask AI about this incident**. Expect **roughly 2.5 to 3.5 minutes** on this laptop (measured, see below).
5. Stop Ollama (or set `OLLAMA_URL` to a dead address for the Python service): the assistant shows "AI service unavailable"; everything else keeps working.

Full 5-minute script: [docs/demo-script.md](docs/demo-script.md).

## Tests (all were executed; results are in docs/progress.md)
```powershell
dotnet test                                                        # 173 .NET tests
cd python-ai; .\.venv\Scripts\python.exe -m pytest                 # 101 Python tests (no Ollama needed)
cd ../replay; npm ci; npm test                                    # 31 replay tests
npx playwright install chromium; npm run test:browser              # 12 browser tests
```

## Resetting demo data
Nothing is ever deleted at startup. To clear telemetry, anomalies, incidents and copilot history during development:
```powershell
psql -h localhost -U warehouseops -d warehouseops -f database/reset-dev-data.sql
```
Equipment and SOP documents are kept; the app re-seeds anything missing when it starts.

## Measured performance (this machine: i7-1165G7, 4 cores, CPU-only, on battery, about 2 GB free RAM)
- Normal dashboard/API calls: well under a second locally (not load-tested).
- Copilot answer with `llama3.2:3b`: **156 to 207 s** in five successful live runs (about 1,250 prompt tokens; the CPU processed roughly 13 to 19 prompt tokens/s and generated 6 to 13 tokens/s). Two attempts failed cleanly (see docs/copilot.md). This depends heavily on hardware, power mode and especially free RAM.

## Known limitations
See [docs/known-limitations.md](docs/known-limitations.md). Most important: no live openTCS, no authentication (single-operator demo), synthetic data and simulation thresholds only, slow CPU-only AI, IsolationForest not implemented.

## Independence and third-party code
OpsPilot AI is an independent demonstration of warehouse monitoring and incident management. All equipment and telemetry are simulated.
It includes an adapter written for the openTCS web API, which has not yet been tested against a live system. OpsPilot AI is not
affiliated with or endorsed by Fraunhofer IML or the openTCS project.

Bundled libraries and their licences: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Documentation
[architecture](docs/architecture.md) · [API](docs/api.md) · [anomaly detection](docs/anomaly-detection.md) · [incidents](docs/incident-management.md) · [copilot](docs/copilot.md) · [openTCS status](docs/openTCS-integration.md) · [Fault Replay](docs/replay.md) · [assumptions](docs/assumptions.md) · [progress](docs/progress.md) · [demo script](docs/demo-script.md)
