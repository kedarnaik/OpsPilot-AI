# OpsPilot AI: Technical Requirements Document (TRD)

| | |
|---|---|
| Version | 1.0 (as-built baseline, with target-state notes) |
| Date | 2026-10-02 |
| Status | Draft for review |
| Companion | [BRD.md](BRD.md) |
| Code | this repository |

Where this document says **As-built** it describes the delivered MVP; **Target** marks what production would need.

## 1. System overview
```
 Browser (Razor pages + vanilla JS, Chart.js, Bootstrap)
        | HTTP, polling every 5 s
        v
 ASP.NET Core 9 (single process: Razor Pages + REST controllers + hosted services)
   |-- EF Core / Npgsql --> PostgreSQL 16+ (tested 18)
   |-- ITransportSystemAdapter --> DemoTransportAdapter (used) | OpenTcsAdapter (written, unverified)
   |-- HTTP --> Python FastAPI (127.0.0.1:8000): anomaly rules + copilot prompt/validation
                                   |-- HTTP --> Ollama (local, llama3.2:3b)
```
Five runtime processes: web app, Python service, PostgreSQL, Ollama, (optional) openTCS.

## 2. Technology stack
| Layer | Choice | Notes |
|---|---|---|
| Web/API | ASP.NET Core 9, Razor Pages, controllers | Swagger in Development |
| UI | Server-rendered pages, vanilla JS modules, Bootstrap 5.3.3, Chart.js 4.4.4 | Vendored in `wwwroot/lib`, works offline |
| Persistence | PostgreSQL, EF Core 9 + Npgsql, code-first migrations (5) | Migrate and additive seed at startup |
| Detection/AI service | Python 3.10+, FastAPI/uvicorn | Deterministic rules; prompt building; output validation |
| LLM | Ollama, `llama3.2:3b`, JSON-schema constrained output | temp 0.2, ctx 3072, max 380 tokens, `num_batch` 128 |
| Tests | xUnit (139, EF InMemory for service logic), pytest (84) | PostgreSQL trigger and `xmin` verified manually |
| Config | `appsettings*.json`, environment variables, git-ignored `.env` | Secrets never committed |

## 3. Architecture decisions
| # | Decision | Rationale | Trade-off |
|---|---|---|---|
| AD-1 | Modular monolith (Web + Tests projects, folders for domain/data/services) | Five-day MVP | Later split into projects/services |
| AD-2 | Polling (5 s) rather than SignalR | Simple, adequate for 5 vehicles | Latency up to 5 s; more requests at scale |
| AD-3 | Narrow telemetry table, one row per metric | Simple charting and evidence reference | About 86,000 rows per vehicle/day at 5 s; pruned at 24 h |
| AD-4 | Rules before ML | Explainability | No learned behaviour |
| AD-5 | Incident per asset with dedup counter | Avoid alert floods | Title is a snapshot of first detection |
| AD-6 | Database is source of truth; model only rephrases retrieved records | Trust | Answer quality bounded by retrieval |
| AD-7 | Transport adapter interface with Demo and openTCS implementations | Replace simulation later | openTCS mapping unverified |
| AD-8 | Python isolated behind HTTP, localhost only, no DB access | Least privilege, failure isolation | Extra hop |

## 4. Data model (as-built)
| Table | Key fields |
|---|---|
| `equipment` | Id, ExternalReference (`AMR-001..005`), Name, Type, OperationalStatus (Normal/Warning/Fault/Offline), TelemetrySource |
| `telemetry_event` | Id, EquipmentId, MetricName, Value, Unit, TimestampUtc, DataSource |
| `anomaly_event` | Id, EquipmentId, TelemetryEventId (trigger), MetricName, ObservedValue, DetectionMethod, Severity, BaselineValue, Explanation, DetectedAtUtc |
| `incident` | Id, EquipmentId, AnomalyEventId (source), Title, Description, Severity, Status, OccurrenceCount, LastOccurrenceAtUtc, AcknowledgedBy/At, ResolutionNotes, ResolvedAt, ClosedAt, **xmin** concurrency token |
| `incident_activity` | Id, IncidentId, ActionType, Actor, FromStatus, ToStatus, Comment, TimestampUtc. **Append-only: DB trigger rejects UPDATE and DELETE** |
| `knowledge_document` | SOP markdown loaded from `database/seed/sop/*.md` (insert/refresh, never delete) |
| `copilot_session` | Question, scope, answer JSON, model, elapsed, timestamp |
| `transport_task` | Defined; not populated (tasks read live from the adapter) |

Retention: telemetry older than 24 h pruned hourly by the generator. Dev reset script `database/reset-dev-data.sql` (manual, TRUNCATE).

## 5. Interfaces
Full list in `docs/api.md`. Summary:
| Area | Endpoints |
|---|---|
| Health/dashboard | `GET /api/health`, `/api/dashboard/summary`, `/api/transport/tasks` |
| Equipment/telemetry | `GET /api/equipment[/{id}]`, `/api/equipment/{id}/telemetry[?minutes&metric]`, `/telemetry/latest`; `POST /api/telemetry` (202/400/404) |
| Anomalies | `GET /api/anomalies[/{id}]`, `POST /api/anomalies/evaluate` (no persistence, 503 if detector down) |
| Incidents | `GET /api/incidents`, `/{id}`, `/activity`; `POST /{id}/acknowledge|investigate|resolve|close|comments` (409 with `allowedActions`) |
| Copilot | `POST /api/copilot/ask` (200/400/404/429/502/503/504), `GET /status`, `GET /sessions` |
| Demo (Development only) | `GET /api/demo/scenarios`, `POST /api/demo/scenarios/{name}/run` |
| Python (internal) | `POST /anomalies/evaluate`, `GET /anomalies/config`, copilot endpoints |

Errors use ProblemDetails via a global exception handler. **Target:** API versioning, pagination contract, auth on all routes, rate limiting.

## 6. Functional technical requirements
### 6.1 Telemetry (BR-04, BR-05)
- TR-01 Generator service writes one reading per vehicle every 5 s for scenarios NORMAL/WARNING/FAULT; scenario state in memory.
- TR-02 `TelemetryValidator` rejects non-finite or out-of-range values (garbage guard, not alarm limits).
- TR-03 Data is stale after 15 s; active equipment = not Offline and not stale; UI shows DISCONNECTED/STALE states.

### 6.2 Anomaly detection (BR-10..13)
| Metric | Warning | Critical |
|---|---|---|
| Motor temperature | 70 C | 85 C |
| Vibration index | 0.5 | 1.0 |
| Task duration | 180 s | 300 s |
| Stop/retry count | 3 | 6 |
| Battery (at or below) | 15 % | 8 % |
- TR-10 Repeated-delay: at least 3 of last 5 durations at or above 180 s.
- TR-11 Rolling baseline (temperature, vibration, duration): at least 12 readings, at least 4 standard deviations above the mean and at least 5 % above; suppressed where a threshold rule already applies.
- TR-12 ASP.NET sends the latest reading plus up to 30 readings from the last 5 minutes; persists results referencing the trigger row; suppresses identical (equipment, metric, method) results within 60 s unless severity escalates.
- TR-13 Detector failure: telemetry still stored, status shows Unavailable (never a false None), health Degraded, one attempt per tick, no retry loop.

### 6.3 Incidents (BR-20..24)
- TR-20 After each detector run, WARNING or higher opens an incident or updates the active one (counter, last seen, severity escalation logged).
- TR-21 State machine Open to Acknowledged to Investigating to Resolved to Closed; invalid transition returns 409 with allowed actions; resolve requires notes.
- TR-22 Cooldown 120 s after resolve before a new incident opens (`Incident:CooldownSeconds`).
- TR-23 Optimistic concurrency with `xmin`; operator receives 409, detector skips the occurrence.
- TR-24 Incident services have no dependency on equipment or transport command paths (unit-tested).

### 6.4 Copilot (BR-30..37)
- TR-30 Scope resolution: selected incident, equipment named in the question, else fleet.
- TR-31 Retrieval by predefined parameterised EF queries: equipment status, last 2 readings x 5 metrics, 12-reading trend, 5 anomalies, scoped incident plus 3, 2 operator comments, 2 SOP excerpts by keyword and synonym map. No model-written SQL, no vector store.
- TR-32 No evidence for scope: rule-based "insufficient evidence" reply, model not called.
- TR-33 Untrusted text sanitised (angle brackets and code fences neutralised, control characters removed), length-capped, fenced as data; system prompt instructs to ignore instructions inside it.
- TR-34 Output schema: summary, observations, possibleCauses, recommendedInvestigations, evidenceReferences, limitations, generatedBy, model, elapsed. Fixed limitation statements appended.
- TR-35 References validated against retrieved ids in Python and again in ASP.NET; invented ones removed. Placeholder text filtered.
- TR-36 One request at a time (429 otherwise); cancellation propagates browser to ASP.NET to Python to Ollama (idle in about 2 s measured); timeouts: Python 280 s, app 300 s; 503 unreachable, 504 timeout, 502 unusable/over-budget output.
- TR-37 No write path other than storing its own session history.

### 6.5 UI
- TR-40 Pages: Overview `/`, Equipment `/Equipment`, Incidents `/Incidents`, Assistant `/Assistant`; shared layout with mode and connection badges.
- TR-41 Dashboard polls every 5 s; charts redraw on equipment or range change.
- TR-42 Dark Bootstrap theme; Bootstrap grid responsive; tablet/mobile layout not verified.

### 6.6 Transport integration
- TR-50 `ITransportSystemAdapter` is read-only; no command methods exist.
- TR-51 `DemoTransportAdapter` deterministic, static locations, labelled DEMO MODE.
- TR-52 `OpenTcsAdapter` uses web API v8 (`POST /login` cookie session, `GET /kernel/version`, `/vehicles`, `/transportOrders`, default port 55300). Selected with `Transport__Adapter=OpenTcs`. **Unverified against a live kernel.**

## 7. Non-functional requirements
| ID | Area | Requirement | As-built | Target |
|---|---|---|---|---|
| NF-01 | Performance | Normal API calls | Under 1 s locally, not load-tested | p95 targets and load test |
| NF-02 | Performance | Copilot answer | 156 to 207 s on i7-1165G7 CPU | Under 30 s with GPU/smaller model/hosted option |
| NF-03 | Availability | Component failure isolation | Defined per component (Python, Ollama, DB, openTCS down) | HA, health probes, restarts |
| NF-04 | Security | Network exposure | Loopback only, no auth | AuthN/Z, TLS, RBAC, audit of identity |
| NF-05 | Security | Secrets | `.env` git-ignored, env vars | Vault/managed secrets |
| NF-06 | Security | Prompt injection | Sanitise, fence, validate refs, read-only AI | Red-team evaluation set |
| NF-07 | Data integrity | Audit immutability | DB trigger | Plus backups/PITR |
| NF-08 | Observability | Logging | Console logging, `/api/health` | Structured logs, metrics, tracing, alerts |
| NF-09 | Maintainability | Test coverage | 139 xUnit + 84 pytest | Add UI smoke, PostgreSQL integration tests, CI |
| NF-10 | Portability | Offline | Vendored front-end libs, local model | Containerise all services |
| NF-11 | Scalability | Fleet size | 5 vehicles, single node | Define scale, partitioned telemetry, queue ingest |
| NF-12 | Compliance | Data privacy | Synthetic data only | Data classification and retention policy |

## 8. Configuration
Key settings: `ConnectionStrings__Default`, `ASPNETCORE_ENVIRONMENT` (Development enables Swagger and scenario routes), `Transport__Adapter` (Demo/OpenTcs), `OpenTcs__BaseUrl/Username/Password`, `Anomaly__ServiceUrl`, `Incident:MinSeverity`, `Incident:CooldownSeconds`, `Database:MigrateOnStartup`, `Demo:EnableScenarioRoutes`, `OLLAMA_URL` (Python service).

## 9. Deployment and environment
As-built: manual start of Python (uvicorn), web app (`dotnet run`), PostgreSQL service, Ollama app. Requires about 3 GB free RAM for the model. Optional `compose.yaml` for PostgreSQL only. **Target:** containers for all services, CI build/test, environment promotion, migration strategy with rollback.

## 10. Testing approach
Unit tests for validator, detector rules, incident workflow, retrieval, copilot logic (xUnit with InMemory; pytest). Manual live verification for trigger, `xmin`, Ollama failure modes and one prompt-injection run. **Gaps:** no automated browser tests, no PostgreSQL-backed integration tests, no AI quality benchmark, no load test.

## 11. Risks and technical debt
| Item | Impact |
|---|---|
| openTCS adapter field mapping unverified | Live integration may fail |
| Thresholds tuned only on synthetic scenarios | Not valid for real equipment |
| Rolling baseline adapts to sustained fault after about 30 readings | Threshold rules cover it; document |
| Scenario state in memory | Resets on restart |
| `transport_task` table unused | Dead schema until persisting tasks |
| No auth; actor is free text | Local use only |
| Keyword retrieval only | Differently worded questions may miss SOPs |
| Single-question copilot | No concurrency |

## 12. Requirements traceability
| Business req | Technical req | Code area |
|---|---|---|
| BR-01..03, BR-05 | TR-03, TR-40, TR-41, TR-50, TR-51 | `Dashboard/`, `Pages/Index.cshtml`, `wwwroot/js/overview.js`, `Transport/` |
| BR-04 | TR-01, TR-02, TR-41 | `Telemetry/`, `Pages/Equipment.cshtml`, `equipment.js` |
| BR-10..13 | TR-10..13 | `python-ai/app/anomaly.py`, `Anomalies/` |
| BR-20..24 | TR-20..24 | `Incidents/`, `Domain/Incident.cs`, DB trigger in migration `AddIncidents` |
| BR-30..37 | TR-30..37 | `Copilot/`, `python-ai/app/copilot.py`, `Pages/Assistant.cshtml` |
| BR-40..43 | TR-51, TR-52, `/api/health`, scenario routes | `Controllers/HealthController.cs`, `Telemetry/Scenario.cs` |
| BR-25, BR-44 | NF-04 (target) | Not built |
