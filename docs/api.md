# API reference

Base URL `http://localhost:5080`. Interactive Swagger UI at `/swagger` (Development only). JSON, camelCase, UTC timestamps.
Errors use RFC 7807 problem details (`title`, `status`, `detail`). No authentication: local single-operator demo.

## Health and dashboard
| Method | Path | Notes |
|---|---|---|
| GET | `/api/health` | Database, transport mode (DEMO or openTCS), anomaly detector, copilot status. 503 if the database is down |
| GET | `/api/dashboard/summary` | KPIs (null = Unavailable), vehicles, transport tasks, detector state, notes |
| GET | `/api/transport/tasks` | Transport orders from the adapter, with source label; 503 if not connected |

## Equipment and telemetry
| Method | Path | Notes |
|---|---|---|
| GET | `/api/equipment`, `/api/equipment/{idOrRef}` | Registry (`AMR-001`..`AMR-005`) |
| GET | `/api/equipment/{id}/telemetry?minutes=60&metric=` | History, 1 to 1440 minutes; 400 on unknown metric |
| GET | `/api/equipment/{id}/telemetry/latest` | Latest values, age, `isStale`, data source |
| POST | `/api/telemetry` | Ingest one reading. 202 accepted, 400 invalid, 404 unknown equipment |

Example ingest body:
```json
{ "equipmentId": "AMR-004", "timestampUtc": "2026-09-30T10:00:00Z", "source": "synthetic-telemetry",
  "motorTemperatureC": 82.0, "batteryPercent": 62.0, "vibrationIndex": 0.76,
  "taskDurationSeconds": 195, "stopRetryCount": 4, "operationalStatus": "WARNING" }
```

## Anomalies
| Method | Path | Notes |
|---|---|---|
| GET | `/api/anomalies?equipmentId=&minutes=60&limit=50` | Persisted results |
| GET | `/api/anomalies/{id}` | Result plus the supporting telemetry row |
| POST | `/api/anomalies/evaluate` | Evaluate a supplied reading against stored history; persists nothing; 503 if the detector is down |

## Incidents
| Method | Path | Notes |
|---|---|---|
| GET | `/api/incidents?status=ACTIVE\|ALL\|OPEN\|...&equipmentId=&limit=` | List |
| GET | `/api/incidents/{id}` | Detail, audit timeline, evidence, allowed actions |
| GET | `/api/incidents/activity?limit=10` | Recent activity across incidents |
| POST | `/api/incidents/{id}/acknowledge` `/investigate` `/resolve` `/close` | Body `{ "actor": "name", "comment": "..." }`; resolve requires a comment (notes). 409 with `allowedActions` for an invalid transition |
| POST | `/api/incidents/{id}/comments` | Body as above; comment required; not allowed once closed |

## AI copilot
| Method | Path | Notes |
|---|---|---|
| POST | `/api/copilot/ask` | Body `{ "question": "...", "incidentId": 3 }` (`incidentId` optional; equipment can be named in the question). 200 answer, 400 invalid, 404 unknown incident, 429 another question is still being answered, 502 unusable model output, 503 AI unavailable (Ollama not reachable), 504 timed out (Ollama running but too slow). Cancelling the HTTP request stops generation |
| GET | `/api/copilot/status` | Python service, Ollama and model availability |
| GET | `/api/copilot/sessions?incidentId=&limit=10` | Question history |

## Demo scenarios (Development environment only; 404 otherwise)
| Method | Path | Notes |
|---|---|---|
| GET | `/api/demo/scenarios` | Available names and current scenario per vehicle |
| POST | `/api/demo/scenarios/{name}/run?equipmentId=` | `normal`, `warning`, `fault` (per vehicle or all) plus `healthy` and `abnormal-vehicle` |

## Python service (127.0.0.1:8000, internal)
`GET /health`, `GET /anomalies/config`, `POST /anomalies/evaluate`, `GET /copilot/status`, `POST /copilot/ask`.
