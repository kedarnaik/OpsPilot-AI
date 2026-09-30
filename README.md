# WarehouseOps AI (Day 1 foundation)

Local-first demo: ASP.NET Core + PostgreSQL (+ later Python/Ollama). Not a real WMS. Currently **DEMO MODE** transport data.

## Run (Windows, PowerShell)
```powershell
cd warehouseops-ai
copy .env.example .env      # then edit POSTGRES_PASSWORD and the connection string password
docker compose up -d
$env:ConnectionStrings__Default = "Host=localhost;Port=5433;Database=warehouseops;Username=warehouseops;Password=<your password>"
dotnet run --project src/WarehouseOps.Web --no-launch-profile
```
Open http://localhost:5080/api/health and http://localhost:5080/swagger (Development only: set `ASPNETCORE_ENVIRONMENT=Development`).

Tests: `dotnet test`
