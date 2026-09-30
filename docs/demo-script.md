# Demo script (target five minutes of talking; realistic slot: 6 to 7 minutes)

Audience: hiring panel for a Technical Programme Manager, Fulfilment Technology role. Goal: show a working slice of an
automated-warehouse operations tool, how it is built, and where the honest limits are.

**Timing, honestly:** the local model needs about 2.5 to 3.5 minutes per answer on this laptop (measured 156 to 207 s). The script
therefore *starts the AI question early and overlaps the wait* with the incident walkthrough. Even so, plan a 6 to 7 minute slot.
If the answer is not back when you need it, say so and show the "AI unavailable" behaviour instead; that is a legitimate part of the demo.

## Before you start (5 minutes earlier)
1. Plug the laptop into power; **close browsers and heavy apps** (the AI runs on the CPU and free RAM matters most; with about 0.2 GB free it was slowest).
2. Start the Python service and the web app (README, "Start everything"). Confirm `http://localhost:5080/api/health` shows the database, detector and copilot as available.
3. **Warm the model once**: on the AI Assistant screen ask any question and wait for it (loads `llama3.2:3b` into memory; later answers skip the load time).
4. Optional clean slate: `psql ... -f database/reset-dev-data.sql`, then restart the web app.
5. Set `ASPNETCORE_ENVIRONMENT=Development` (scenario control and Swagger). Open **two browser tabs**: Overview in tab 1, nothing in tab 2 yet.

## Script
| Time | Say and do |
|---|---|
| 0:00 | **Overview (tab 1).** "Five simulated vehicles, telemetry every five seconds, stored in PostgreSQL. Note the DEMO MODE badge: transport data is simulated; I did not connect a live openTCS kernel, and the screen says so instead of pretending." Point at KPIs (values I cannot derive show *Unavailable*), the map and the connection badge. |
| 0:45 | **Trigger the abnormal vehicle.** Equipment screen, choose AMR-004, scenario **Warning**, Apply (or `POST /api/demo/scenarios/abnormal-vehicle/run`). "Motor temperature and vibration are synthetic; openTCS would not supply them." |
| 1:15 | **Explainable anomaly.** Within about 15 s the anomaly table fills. Read one explanation aloud ("72 C is at or above the configured warning limit of 70 C, a simulation assumption"). "Rules first, no ML: every result says why. Limits are labelled as assumptions, not manufacturer numbers." |
| 1:45 | **Start the AI early (tab 2).** Open Incidents, click the AMR-004 incident, press *Ask AI about this incident*, then **Ask** on "Why is AMR-004 running slower than normal?". **Leave tab 2 open** (navigating away cancels the request). Switch back to tab 1. |
| 2:00 | **Incident walkthrough (tab 1, Incidents screen) while the model works.** "One incident per vehicle, not hundreds: repeats increase a counter." Acknowledge, Start investigation, add a comment; show the timeline: "the audit table is append-only, enforced by a database trigger." |
| 3:00 | **Architecture while you wait.** ASP.NET retrieves a small fixed evidence set with predefined queries (no model-written SQL); Python builds the prompt; a local model answers; every cited reference is re-checked against the retrieved records. Nothing leaves the machine; no paid API. |
| ~4:30 to 5:30 | **Read the answer (tab 2) once it lands.** Observations vs *Possible causes: hypotheses only* vs suggested checks. Click two evidence references to show the exact stored records. "The system removes any reference the model invents. A small model can still be vague, which is why the records are one click away." |
| next | **AI unavailable.** Stop Ollama (tray icon, Quit) or restart the Python service with `OLLAMA_URL` pointing nowhere. Ask again: "AI service unavailable", no invented answer, returned in about two seconds. Then show telemetry and incidents still working. |
| close | State the limits (below) and what you would do next. |

## If something goes wrong
- The AI is slow: keep talking through the architecture; do not click Ask twice. A timeout returns a clear 503 message, which doubles as the fallback demo.
- The AI says it ran out of its answer budget (HTTP 502): ask a narrower question (for example about one incident, not the whole fleet).
- Nothing in Overview changes: check the connection badge and `api/health`; the page shows a DISCONNECTED banner and STALE markers rather than silently showing old numbers.
- Avoid claiming: real robot control, real sensor data, live openTCS, production security, or that the AI is always right.

## Honest limits to say out loud
Synthetic data; DEMO MODE transport; no authentication; thresholds are demonstration assumptions; the AI can be wrong and is slow on CPU; fleet-wide questions were less reliable than incident questions; the ML part (IsolationForest) is not built.
