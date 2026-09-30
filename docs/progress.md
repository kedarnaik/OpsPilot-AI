# Progress tracker

Status values: TODO, IN PROGRESS, VERIFIED, BLOCKED, DEFERRED

## Day 1 - Foundation and simulation
| Task | Status | Notes |
|---|---|---|
| Inspect environment | VERIFIED | See docs/assumptions.md |
| Solution + ASP.NET Core app (net9.0) | VERIFIED | `dotnet build`: 0 errors |
| PostgreSQL + EF Core + migration `InitialFoundation` | VERIFIED | Applied automatically at startup against local PostgreSQL 18 (switched from Docker) |
| Equipment + TransportTask models | VERIFIED | tables `equipment`, `transport_task` exist |
| `ITransportSystemAdapter` + `DemoTransportAdapter` | VERIFIED | 4 xUnit tests pass |
| `OpenTcsAdapter` (v8 web API, read-only) | IN PROGRESS | Compiles; NOT run against a live kernel |
| openTCS live connectivity test | BLOCKED | No JDK 21 on machine; see docs/openTCS-integration.md |
| Seed 5 AMRs + 7 locations | VERIFIED | Vehicles seeded in DB (idempotent, re-run keeps 5). Locations live in the demo adapter, not DB |
| `GET /api/health`, `/api/equipment[/{id}]` | VERIFIED | Real HTTP calls; DB-down returns 503 |
| Later days (2-5) | TODO | Awaiting approval |
