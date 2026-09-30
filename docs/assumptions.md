# Assumptions and decisions (Day 1)

- Target framework is **net9.0**: the machine has SDK 10 but the installed `dotnet-ef` tool and runtime pins are 9.x; EF Core / Npgsql 9.0.x used.
- **Two .NET projects** (Web, Tests) instead of four; Domain/Data/Transport are folders inside Web. Reason: less ceremony for a 5-day MVP.
- PostgreSQL: the app uses the **local PostgreSQL 18 on localhost:5432** (role and database `warehouseops`, created manually by the user). `compose.yaml` remains as an optional Docker alternative (port 5433) and is not used by default.
- Credentials live only in the git-ignored `.env`; `.env.example` has placeholders.
- Migrations and seeding run at startup (`Database:MigrateOnStartup`, default true); seeding is additive and never deletes.
- Warehouse locations are a static list in the demo adapter; no DB table yet.
- The app binds to `http://localhost:5080`.

## Day 2 assumptions
- Telemetry is stored one row per metric (`telemetry_event`), as in the requested data model; `stopRetryCount` is stored as a number.
- Synthetic scenario values (NORMAL 45 C / WARNING 72 C / FAULT 92 C etc.) are illustrative simulation assumptions, not manufacturer limits.
- Validation ranges (e.g. temperature -20..200 C) only reject garbage input; they are not alarm thresholds (those arrive on Day 3).
- Telemetry is "stale" after 15 s (three missed cycles). "Active equipment" = not Offline and not stale.
- Scenario selection is in memory and resets to NORMAL on restart. Scenario routes and Swagger only work in the Development environment (or with `Demo:EnableScenarioRoutes=true`).
- Retention: telemetry older than 24 h is pruned by the running generator (hourly); nothing is deleted at startup.
- "Completed orders" counts FINISHED orders reported by the transport source (not restricted to today because the demo adapter has no timestamps).
- Bootstrap 5.3.3 and Chart.js 4.4.4 are vendored under `wwwroot/lib` (downloaded once from jsDelivr) so the demo works offline.
- Transport tasks are read live from the adapter; the `transport_task` table is not populated yet.

## Day 3 assumptions
- Anomaly limits (70/85 C, 0.5/1.0 vibration, 180/300 s, 3/6 stops, battery 15/8 %) are simulation assumptions; see docs/anomaly-detection.md.
- The API returns a list of results per reading (adapted from the single-result illustration in the brief).
- Only the last 5 minutes of history are sent to the detector, so a restart never compares against stale data.
- `POST /api/telemetry` evaluates the newest stored reading of that asset, which is the posted reading unless a newer one arrived in between (e.g. from the generator).
- `anomaly_event` stores the compared threshold or rolling mean in `BaselineValue`; the z-score appears only in the explanation text.
- The Python service binds to 127.0.0.1:8000; the default URL in the app is `http://127.0.0.1:8000` (`Anomaly__ServiceUrl` to override).

## Day 4 assumptions
- One active incident per equipment, not per metric. Its title and description are a snapshot of the first detector run; later anomalies appear as evidence.
- WARNING or higher opens an incident (`Incident:MinSeverity`). Resolved-but-not-closed incidents are not "active", so a persisting condition opens a new incident once the 120 s cooldown ends.
- Actor is a free-text name without authentication (single-operator demo). Nothing here is enterprise-grade access control.
- Evidence shown for an incident is the anomaly events of that asset from one minute before it opened until it closed (or now), capped at 30.
- Tests use the EF Core InMemory provider for service logic; PostgreSQL behaviour (trigger, xmin) was verified live.

## Day 5 assumptions
- Model: `llama3.2:3b` via Ollama's `/api/chat` with a JSON-schema constrained answer, temperature 0.2, context 3072, at most 380 generated tokens. Chosen because it was the model you approved; it is small enough for a laptop.
- The evidence set is intentionally tiny (see docs/copilot.md) because prompt processing on this CPU is only about 13 to 19 tokens per second.
- When there is no telemetry, anomaly or incident for the scope, the answer is a rule-based "not enough stored evidence" message and the model is not called.
- SOP documents live in `database/seed/sop/*.md` and are loaded into PostgreSQL at startup (inserted if missing, refreshed if the file changed, never deleted).
- Scenario 4 ("stop Ollama") was executed by making the Ollama address unreachable for the Python service and by stopping the Python service; the Ollama desktop app itself was left running.
- Operator comments are untrusted input; each recent comment becomes its own capped, sanitised evidence record.
