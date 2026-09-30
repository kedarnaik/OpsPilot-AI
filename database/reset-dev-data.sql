-- Development reset: clears generated demo data. Run manually; the application never does this on startup.
--   psql -h localhost -U warehouseops -d warehouseops -f database/reset-dev-data.sql
-- Kept: equipment, knowledge_document (SOPs), transport_task, EF migration history.
-- TRUNCATE is used on purpose: incident_activity is append-only for normal statements (a trigger rejects UPDATE/DELETE),
-- and this script is the explicit, deliberate development exception.
BEGIN;
TRUNCATE TABLE copilot_session, incident_activity, incident, anomaly_event, telemetry_event RESTART IDENTITY;
UPDATE equipment SET "OperationalStatus" = 'Normal';
COMMIT;
