# Assumptions and decisions (Day 1)

- Target framework is **net9.0**: the machine has SDK 10 but the installed `dotnet-ef` tool and runtime pins are 9.x; EF Core / Npgsql 9.0.x used.
- **Two .NET projects** (Web, Tests) instead of four; Domain/Data/Transport are folders inside Web. Reason: less ceremony for a 5-day MVP.
- PostgreSQL runs in Docker (`compose.yaml`, host port 5433, loopback only). The pre-existing local PostgreSQL on 5432 is not touched.
- Credentials live only in the git-ignored `.env`; `.env.example` has placeholders.
- Migrations and seeding run at startup (`Database:MigrateOnStartup`, default true); seeding is additive and never deletes.
- Warehouse locations are a static list in the demo adapter; no DB table yet.
- The app binds to `http://localhost:5080`.
