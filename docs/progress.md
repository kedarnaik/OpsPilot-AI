# Progress tracker

Status values: TODO, IN PROGRESS, VERIFIED, BLOCKED, DEFERRED

## Day 1 - Foundation and simulation
| Task | Status | Notes |
|---|---|---|
| Inspect environment | VERIFIED | See docs/assumptions.md |
| Solution + ASP.NET Core app (net9.0) | VERIFIED | `dotnet build`: 0 errors |
| PostgreSQL + EF Core migrations | VERIFIED | Local PostgreSQL 18, applied at startup |
| Equipment + TransportTask models, seed of 5 AMRs | VERIFIED | Idempotent |
| `ITransportSystemAdapter` + `DemoTransportAdapter` | VERIFIED | Labelled DEMO MODE |
| `OpenTcsAdapter` (v8 web API, read-only) | IN PROGRESS | Compiles; vehicle `state` object shape fixed on Day 2 from the spec; NOT run against a live kernel |
| openTCS live connectivity test | BLOCKED | No JDK 21 installed; needs approval, see docs/openTCS-integration.md |
| `/api/health`, `/api/equipment[/{id}]` | VERIFIED | |

## Day 2 - Telemetry and dashboard
| Task | Status | Notes |
|---|---|---|
| Synthetic telemetry generator (5 s, cancellable, retention 24 h) | VERIFIED | Measured mean gap 5.00 s (min 4.98, max 5.02) over 5 assets |
| Ingest endpoint `POST /api/telemetry` + validation | VERIFIED | 400 for out-of-range/malformed, 404 unknown equipment, 202 valid |
| Telemetry stored in PostgreSQL (`telemetry_event`, migration `AddTelemetry`) | VERIFIED | Rows counted in DB, 5 metrics x 5 assets |
| Latest + history endpoints | VERIFIED | `/api/equipment/{id}/telemetry[/latest]` |
| `GET /api/dashboard/summary`, `GET /api/transport/tasks` | VERIFIED | Null KPIs shown as "Unavailable" |
| Overview screen: KPIs, SVG map, equipment table, selected panel, task panel | VERIFIED | Checked in the browser pane; updates without reload |
| Equipment screen: selector, 4 charts, latest readings, source + stale indicators | VERIFIED | |
| Scenario selection NORMAL/WARNING/FAULT | VERIFIED | `POST /api/demo/scenarios/{name}/run`; 404 outside Development |
| Disconnected banner / stale badge | VERIFIED | Server stopped: banner shown; generator off: STALE after 15 s |
| Operational activity feed | DEFERRED | Needs incidents (Day 4); placeholder text shown |
| Anomaly badge | VERIFIED | Delivered on Day 3 |
| Incidents KPI | DEFERRED | Day 4; shown as Unavailable |
| Incidents and AI Assistant screens | TODO | Days 4 and 5 |
| Tablet layout | NOT VERIFIED | Bootstrap responsive grid used; only the narrow browser pane was viewed |

## Day 3 - Anomaly detection
| Task | Status | Notes |
|---|---|---|
| Python FastAPI service (`python-ai/`), contracts, `/anomalies/evaluate`, `/health`, `/anomalies/config` | VERIFIED | pytest: 24 passed |
| Deterministic thresholds (temp, vibration, task duration, stop/retry, battery) | VERIFIED | |
| Repeated task delay + rolling baseline (z-score, upward only) | VERIFIED | Unit tests; baseline fired only in tests, not in live scenarios (thresholds fire first) |
| ASP.NET integration + persistence (`anomaly_event`, migration `AddAnomalies`) | VERIFIED | Live run against PostgreSQL |
| Suppression of repeated identical anomalies | VERIFIED | 93 s continuous condition = 10 rows (2 per rule); unit test: 1 h = 60 rows |
| `GET /api/anomalies`, `/api/anomalies/{id}`, `POST /api/anomalies/evaluate` | VERIFIED | evaluate returns 503 when detector down |
| Dashboard: anomaly KPI, per-vehicle status, anomaly table with evidence | VERIFIED | Overview + Equipment pages checked in browser |
| Normal scenario: no false anomalies | VERIFIED | 110 s live, 5 assets, 0 rows; plus a 500-step simulated normal run in pytest |
| Detection works without Ollama | VERIFIED | Ollama not involved |
| Detector-down handling | VERIFIED | Python killed mid-run: telemetry continues, Health = Degraded, status = Unavailable |
| Stage B IsolationForest | DEFERRED | Optional; see docs/anomaly-detection.md |
| Incidents from anomalies | TODO | Day 4 |

## Days 4-5
TODO, awaiting approval.
