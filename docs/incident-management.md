# Incident management

## Lifecycle
```
OPEN -> ACKNOWLEDGED -> INVESTIGATING -> RESOLVED -> CLOSED
```
No step can be skipped and no state can be revisited. Anything else returns HTTP 409 with the allowed actions.
Comments are allowed until an incident is closed. Resolving requires resolution notes.

| Action | Endpoint | From | To |
|---|---|---|---|
| Acknowledge | `POST /api/incidents/{id}/acknowledge` | OPEN | ACKNOWLEDGED |
| Start investigation | `POST /api/incidents/{id}/investigate` | ACKNOWLEDGED | INVESTIGATING |
| Resolve | `POST /api/incidents/{id}/resolve` (notes required) | INVESTIGATING | RESOLVED |
| Close | `POST /api/incidents/{id}/close` | RESOLVED | CLOSED |
| Comment | `POST /api/incidents/{id}/comments` | any except CLOSED | unchanged |

Request body (all optional except where noted): `{ "actor": "name", "comment": "text" }`. `actor` defaults to `operator`.
Read endpoints: `GET /api/incidents?status=ACTIVE|ALL|OPEN|...&equipmentId=&limit=`, `GET /api/incidents/{id}` (detail, timeline, evidence), `GET /api/incidents/activity?limit=` (feed).

## How incidents are created
After every detector run, if an asset has at least one anomaly of severity WARNING or higher (`Incident:MinSeverity`):
- **No active incident for that asset**: a new incident opens (unless the cooldown below applies). Title and description are generated from the detector results; the first persisted anomaly is the source anomaly.
- **An active incident exists** (OPEN, ACKNOWLEDGED or INVESTIGATING): no new incident. Its occurrence counter and last-seen time are updated, and a severity increase (WARNING to CRITICAL) is logged in the audit history. Repeats are counted, not logged one by one.
- **Cooldown**: after an incident is resolved, no new incident opens for that asset for 120 s (`Incident:CooldownSeconds`). If the condition is still present afterwards, a new incident opens (observed in the live test).

## Audit history
`incident_activity` is append-only. A PostgreSQL trigger rejects every UPDATE and DELETE (verified with real SQL). Each row records action type, actor, from/to status, comment and UTC time.
Actor names are free text: this is a local single-operator demo without authentication, so the actor is not verified.

## Safety
Incident actions change only incident records. They never touch equipment records, simulation scenarios or transport commands (unit test and live check).

## Concurrency
`incident.xmin` (PostgreSQL system column) is an optimistic concurrency token. If the detector and an operator change the same incident at once, the operator receives HTTP 409 and reloads; the detector skips that occurrence.

## Demonstration scenarios
`POST /api/demo/scenarios/healthy/run` sets all assets to normal. `POST /api/demo/scenarios/abnormal-vehicle/run` gives AMR-004 elevated temperature and repeated stops (Warning scenario). The scenario routes exist only in the Development environment.
