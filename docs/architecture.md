# Architecture

## Overview
```
           Operator browser
                  |
                  v
   ASP.NET Core app (Razor pages + REST API)            single process
      |            |                 |
      v            v                 v
 PostgreSQL   Transport adapter   Python FastAPI (127.0.0.1:8000)
 (records)    Demo | openTCS         |                 |
                                     v                 v
                             Anomaly rules      Copilot -> Ollama (local llama3.2:3b)
```
Five processes at runtime: the web app, the Python service, PostgreSQL, Ollama and (optionally, not used live) openTCS.

## Who is responsible for what
| Component | Owns | Does not own |
|---|---|---|
| ASP.NET Core | Orchestration, REST API, validation, persistence, incident lifecycle, audit history, evidence retrieval, dashboard | Any detection maths or language generation |
| PostgreSQL | Equipment, telemetry, anomalies, incidents, audit trail, copilot history, SOP text | Business rules (except the append-only audit trigger) |
| Transport adapter | Read-only view of vehicles and transport orders, always labelled with its source | Commands: none exist in the interface |
| Python service | Deterministic anomaly rules; turning supplied evidence into a structured answer | Database access, any write, any equipment action |
| Ollama | Wording of summaries and suggestions | Truth: it is never a source of records |

Rule of thumb: **the database is the source of truth for application records; the model only rephrases retrieved records.**

## Key decisions (and trade-offs)
- **Two .NET projects instead of four** (`WarehouseOps.Web`, `WarehouseOps.Tests`). Domain, data, services and transport are folders inside the web project. Less ceremony for a five-day MVP; the folder boundaries make a later split straightforward.
- **Polling, not SignalR.** The dashboard polls every 5 s; simpler and adequate for five vehicles. Disconnections and stale data are shown explicitly.
- **Narrow telemetry table** (one row per metric) as in the requested model. Simple to chart and to reference as evidence; costs more rows than a wide table (5 rows per reading, about 86,000 rows per vehicle per day at 5 s, pruned after 24 h).
- **Rules before ML.** Stage A thresholds and rolling statistics are explainable; every result says why. IsolationForest was deferred (docs/anomaly-detection.md).
- **Incidents per equipment, not per anomaly**, with a deduplication counter, so a persistent condition does not create hundreds of incidents.
- **Evidence-limited copilot.** ASP.NET retrieves a small fixed set of records with predefined EF queries (no model-generated SQL), the Python service builds the prompt, and every evidence reference in the answer is checked against the retrieved records twice (Python, then ASP.NET). Details: docs/copilot.md.
- **Two adapters behind one interface.** `DemoTransportAdapter` is deterministic and says DEMO MODE everywhere. `OpenTcsAdapter` uses only endpoints and fields from the openTCS web API v8 specification; it compiles but has **not** been run against a live kernel.

## Data flow: from telemetry to incident to answer
1. A background service creates a synthetic reading per vehicle every 5 s (scenario NORMAL, WARNING or FAULT) and stores it.
2. ASP.NET sends the newest reading plus up to 30 readings from the last 5 minutes to the Python service.
3. Results (threshold, repeated-delay, rolling-baseline) are stored as anomalies, linked to the triggering telemetry row, with suppression of identical repeats for 60 s.
4. WARNING or higher opens (or updates) one incident per vehicle; every operator action is appended to an audit table that the database refuses to update or delete.
5. When an operator asks the copilot, ASP.NET retrieves a bounded evidence set, the Python service asks Ollama for a structured answer, references are re-validated, and the answer and its history are stored.

## Failure isolation
| Failure | Behaviour |
|---|---|
| Python service down | Telemetry still stored; anomaly status shows Unavailable (never a false "None"); health = Degraded; copilot = unavailable |
| Ollama down | Copilot returns HTTP 503 "AI service unavailable"; no answer is invented; nothing else is affected |
| Ollama running but too slow | HTTP 504 "AI answer timed out" (280 s), clearly not reported as unavailable |
| Second question while one runs | HTTP 429 immediately; Ollama is single-threaded, so queueing would only cause timeouts |
| User cancels or leaves the page | The request is cancelled end to end and Ollama stops generating (about 2 s measured) |
| Model returns unusable output | HTTP 502 "AI answer could not be used"; nothing is stored |
| PostgreSQL down | `/api/health` returns 503; the generator logs and retries at the next tick, no crash |
| openTCS down (when enabled) | Health shows NOT CONNECTED; KPIs derived from it show Unavailable |

## Security posture (local demo)
- Services bind to localhost; secrets come from environment variables (`.env` is git-ignored).
- No authentication: the operator name is free text. Do not expose this publicly.
- Stored text (incident descriptions, comments, SOPs) is treated as untrusted input to the model: sanitised, length-capped, fenced and labelled as data. See docs/copilot.md for what was and was not proven.
- The copilot has no tools: it cannot change equipment, incidents, configuration or run commands.
