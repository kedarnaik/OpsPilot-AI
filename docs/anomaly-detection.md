# Anomaly detection (Stage A)

The Python service (`python-ai/`) evaluates telemetry with deterministic rules and simple rolling statistics.
There is no machine learning and no LLM in this path, so detection works without Ollama.

## Flow
1. The telemetry generator (or `POST /api/telemetry`) stores a reading in PostgreSQL.
2. ASP.NET builds an evaluation request: the latest reading plus up to 30 earlier readings from the last 5 minutes.
3. `POST http://127.0.0.1:8000/anomalies/evaluate` returns a list of results (metric, observed value, method, severity, threshold or baseline, explanation).
4. ASP.NET persists results to `anomaly_event`, referencing the telemetry row that triggered each one.
   An identical (equipment, metric, method) result is stored at most once per 60 s unless its severity escalates.

## Rules (all limits are SIMULATION ASSUMPTIONS, not manufacturer limits)
| Metric | Warning | Critical | Direction |
|---|---|---|---|
| Motor temperature | 70 C | 85 C | at or above |
| Vibration index | 0.5 | 1.0 | at or above |
| Task duration | 180 s | 300 s | at or above |
| Stop/retry count | 3 | 6 | at or above |
| Battery | 15 % | 8 % | at or below |

- **repeated-delay**: at least 3 of the last 5 task durations at or above the 180 s warning limit.
- **rolling-baseline**: temperature, vibration and task duration only. Needs at least 12 readings; flags a value at least 4 standard deviations above the rolling mean (and at least 5 % above it). Drops are treated as recovery. It is suppressed for a metric that a rule above already explains.
- Missing metrics are skipped and reported in `skippedMetrics`; implausible or non-finite values are rejected with HTTP 422.

The active limits are visible at `GET http://127.0.0.1:8000/anomalies/config`.

## Accuracy limitations
- Thresholds are illustrative. They were tuned only against the built-in synthetic NORMAL, WARNING and FAULT scenarios, so they say nothing about real equipment.
- Results are rule-based flags, not calibrated failure probabilities. No confidence value is produced.
- The rolling baseline adapts to a sustained problem: after a fault has lasted about 30 readings it becomes the baseline. The threshold rules still flag it.
- Battery is never flagged in the built-in scenarios (the simulator recharges at 20 %); the rule is covered by unit tests only.
- The detector cannot tell a real fault from a simulated one; it sees numbers only.

## Deferred: Stage B (IsolationForest)
Not implemented. It is optional in the brief, and Stage A already covers the required demonstration. If added later it must be trained only on an explicitly identified simulated baseline set, use a score margin (not a fixed contamination rate, which guarantees false positives), and never be presented as a failure probability. `scikit-learn` is therefore not installed.

## Failure behaviour
If the Python service is down, telemetry is still stored, `/api/health` reports Degraded, the dashboard shows anomaly status as "Unavailable" (never a false "None"), and `POST /api/anomalies/evaluate` returns 503. Each tick makes at most one failed attempt; there are no retry loops.
