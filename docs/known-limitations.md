# Known limitations

## Integration
- **openTCS was not run live.** The machine has JDK 11 and 17; this openTCS checkout needs JDK 21. `OpenTcsAdapter` is written against the v8 web API specification (`/login`, `/kernel/version`, `/vehicles`, `/transportOrders`) and compiles, but its field mapping has never been checked against a real response. The application therefore runs in **DEMO MODE** and says so on every screen.
- Warehouse locations for the map are a static list in the demo adapter. With openTCS enabled the map would show "no layout available".

## Data and detection
- All telemetry is synthetic. Motor temperature and vibration are not openTCS data.
- Detection thresholds (70/85 C, 0.5/1.0 vibration, 180/300 s, 3/6 stops, battery 15/8 %) are **simulation assumptions**, tuned only against the built-in scenarios. Results are rule-based flags, not failure probabilities.
- The rolling baseline adapts to a sustained fault after about 30 readings; the threshold rules keep flagging it.
- The low-battery rule is only covered by unit tests: the simulator recharges before reaching it.
- IsolationForest / ML detection is **not implemented** (optional in the brief).

## Incidents
- No authentication: the operator name is free text. Not suitable for anything but a local single-operator demo.
- After an incident is resolved, a 120 s cooldown applies; if the condition persists, a new incident opens afterwards.
- Incident title and description are a snapshot of the first detector run.

## AI copilot
- **Slow on CPU.** Measured 156 to 207 s per answer on the demo laptop (CPU-only, 0.2 to 2.5 GB free RAM). The evidence set is deliberately small to keep it that low. Free RAM matters most: close browsers before a demo.
- A 3B model can produce vague or partly wrong wording. The mechanical safeguards (reference checks, read-only, isolation) do not make the text correct; operators must verify against the cited records.
- Observed weak or failed answers (see docs/copilot.md): one vague answer with a copied placeholder (fixed by filtering), one fleet question that hit the answer-length budget and returned a clear 502. Fleet-wide questions were less reliable than incident questions.
- Only one copilot question can run at a time (a second gets HTTP 429), because Ollama generates one answer at a time.
- Keyword retrieval only; a differently worded question may miss a relevant SOP.
- The prompt-injection test was a single live run (see docs/copilot.md); it is not a security guarantee.
- The three SOP documents are illustrative demo text, not real procedures.

## Platform and testing
- Not load-tested; response times for normal calls were observed locally, not benchmarked.
- Tablet layout was not visually verified (Bootstrap responsive grid only); the browser pane used was narrow.
- .NET tests use the EF Core InMemory provider for service logic; PostgreSQL-specific behaviour (audit trigger, `xmin` concurrency token) was verified manually against a real database, not in automated tests.
- No automated browser (UI smoke) test suite: UI behaviour was checked by driving the pages in a browser and by API calls.
- Scenario selection is in memory and resets when the app restarts.
- The dev reset script (`database/reset-dev-data.sql`) is manual; the application never deletes data at startup.
