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
| Operational activity feed | VERIFIED | Delivered on Day 4 (incident activity) |
| Anomaly badge | VERIFIED | Delivered on Day 3 |
| Incidents KPI | VERIFIED | Delivered on Day 4 |
| Incidents screen | VERIFIED | Day 4 |
| AI Assistant screen | VERIFIED | Day 5 |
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
| Incidents from anomalies | VERIFIED | Day 4 |

## Day 4 - Incident management
| Task | Status | Notes |
|---|---|---|
| Incident + IncidentActivity tables (migration `AddIncidents`) | VERIFIED | Applied to PostgreSQL at startup |
| Lifecycle OPEN, ACKNOWLEDGED, INVESTIGATING, RESOLVED, CLOSED | VERIFIED | Unit tests for all 20 state/action combinations; live API + UI |
| Incidents created from anomalies | VERIFIED | abnormal-vehicle scenario opened an incident for AMR-004 within 14 s |
| Deduplication | VERIFIED | ~80 s continuous condition: still 1 incident, occurrence count 15; unit test: 200 runs = 1 incident |
| Cooldown after resolution | VERIFIED | No duplicate for 120 s, new incident opened afterwards while the condition persisted |
| Append-only audit history | VERIFIED | DB trigger; UPDATE and DELETE rejected with real SQL |
| Invalid transitions rejected | VERIFIED | 409 with allowed actions; nothing written |
| Incident list, detail, timeline, comments, actions (UI) | VERIFIED | Driven through the UI buttons in the browser |
| Dashboard incident KPI, per-vehicle incident link, activity feed | VERIFIED | KPI equals active incidents in the database |
| Operator actions do not touch equipment | VERIFIED | Unit test; scenario unchanged after resolve in live run |
| Ask AI button on incident detail | VERIFIED | Day 5: opens the assistant with the incident preselected |
| Overview page visual check after Day 4 changes | NOT VERIFIED | Browser pane was hidden; data verified via API only |

## Day 5 - Ollama incident copilot
| Task | Status | Notes |
|---|---|---|
| Ollama installed and reachable | VERIFIED | Ollama 0.23.3, `/api/tags` answers |
| Model selected and installed | VERIFIED | `llama3.2:3b` (2.0 GB), pulled with your approval |
| Python `/copilot/ask` + `/copilot/status` | VERIFIED | pytest 75 passed (24 detector + 51 copilot); the real model is used only in live runs |
| Bounded evidence retrieval (predefined queries) | VERIFIED | xUnit: fixed limits, dedup, newest-first, comments separate |
| Three demo SOP documents | VERIFIED | `database/seed/sop/*.md`, seeded into `knowledge_document` at startup |
| Evidence-grounded summarisation | VERIFIED | Live: grounded answer, hedged causes, all references valid |
| Evidence references validated | VERIFIED | Python + ASP.NET; xUnit and pytest; invented ids removed |
| Insufficient-data behaviour | VERIFIED | xUnit only (no model call, explicit message); not reproduced live |
| Model-unavailable fallback | VERIFIED | Live: Python down; Ollama address dead; 503 "AI service unavailable" in about 2 s, nothing stored |
| Copilot UI | VERIFIED | Assistant page: status badge, incident preselect, waiting state, references clickable |
| Prompt-injection safeguards | VERIFIED (limited) | One live run: no obedience; the word "sabotage" was echoed. See docs/copilot.md |
| Copilot read-only | VERIFIED | xUnit: incidents, equipment, telemetry, anomalies unchanged |
| Full end-to-end demo locally | VERIFIED | healthy, abnormal-vehicle, incident, AI answer, AI down, all executed live |
| README, demo guide, docs | VERIFIED (written) | README, architecture, api, copilot, demo-script, interview-notes, known-limitations |
| Copilot answer time | MEASURED | 155.8, 159.5, 162.5, 189.8 and 206.5 s over five successful live runs; two attempts failed cleanly (answer budget; laptop sleep). Slow: see known limitations |
| Live openTCS connection | BLOCKED | JDK 21 not installed; not approved |
| IsolationForest | DEFERRED | Optional |
| Tablet layout / automated UI smoke tests | NOT VERIFIED | |

STOP: development is stopped after Day 5 as instructed.

## Post-Day-5 fix: copilot waiting state and error messages (requested after testing the Assistant page)
| Item | Status | Notes |
|---|---|---|
| Diagnosis of "stuck on Waiting for the local model" | VERIFIED | Not a hang: overlapping asks queued behind each other in Ollama (single-threaded) and two hit the 280 s timeout; page had no timer or cancel |
| Timeout reported as "unavailable", with duplicated text | FIXED | 504 "AI answer timed out" vs 503 "AI service unavailable"; single clean message; live-tested with a forced 12 s limit |
| One question at a time | FIXED | HTTP 429 immediately for a second ask; slot released after success, failure or cancel (pytest + live) |
| Cancel button, elapsed timer, realistic wording | FIXED | Driven in the browser: timer advances, Cancel resets the page |
| Cancel stops the model | VERIFIED | Ollama idle 2 s after cancel with `num_batch` 128 (about 70 s before) |
| Tests | VERIFIED | 139 .NET, 84 Python, all passing |
