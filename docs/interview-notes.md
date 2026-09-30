# Interview notes

## How this relates to automated grocery distribution-centre operations
Large grocery distribution centres run many pieces of automated equipment (shuttles, conveyors, autonomous vehicles, pick stations) coordinated by control software.
The operational questions are similar at any scale:
- Is each asset healthy, and how do we know from the data it sends?
- When something drifts (a vehicle is slower, retries more, runs hot), how quickly is it noticed, and can we explain *why* it was flagged?
- Who owns the problem once it is noticed, and is the handling traceable (acknowledge, investigate, resolve, close)?
- Can people ask for help interpreting the situation without an automated system taking action on its own?

This project is a small, honest model of exactly those questions: telemetry in, an explainable detector, an incident workflow with an audit trail, and a read-only assistant grounded in stored records.
It **does not** replicate any retailer's or automation vendor's systems, data, scale, or safety cases. I have no knowledge of Tesco's internal systems, and nothing here claims equivalence. The vehicle simulation is inspired by the general problem space, and the transport-system integration follows the openTCS public documentation, but no live openTCS kernel was connected.

## What I can speak to as a programme manager
- **Scope control:** five reliable capabilities over twenty half-built ones. Deferred, with reasons: live openTCS (JDK 21 was not installed), IsolationForest (optional; rules already cover the demo).
- **Risk-first sequencing:** the highest-risk integration was identified on day one; when it was blocked, the design used an adapter interface and a clearly labelled demo adapter instead of faking live data.
- **Verification discipline:** every day ended with executed tests and live checks; failures were reported and fixed (for example the first copilot run timed out at 150 s; I measured the cause instead of guessing).
- **Operational safety thinking:** the AI is read-only, cites checkable records, and its failure is isolated. Audit history is append-only at database level.
- **Honest measurement:** copilot latency is about 156 to 207 s on the demo laptop (CPU-only, little free RAM). It is documented, not hidden, and two attempts that failed are documented too.

## Likely questions, with straight answers
- *Is the anomaly detection AI?* Stage A is deterministic rules and simple statistics; deliberately explainable. An ML detector (IsolationForest) is a documented next step, and would need a clearly identified baseline dataset and would not produce failure probabilities.
- *How do you stop the LLM inventing things?* It only sees a small retrieved evidence set; references it cites are checked against that set (twice); the UI shows the underlying records; it cannot act. It can still write vague text, so operators verify.
- *Could this go live on a real site?* No, not as is: no authentication, synthetic telemetry, demonstration thresholds, single node, no load or security testing. It shows the shape of a solution, not a product.
- *Why polling instead of push?* Five vehicles and a five-second cadence; polling is simpler to run and to reason about. SignalR would be a reasonable next step at larger scale.
- *What did openTCS give you?* I verified the web API v8 specification (login, kernel version, vehicles, transport orders) and wrote a read-only adapter against it, but the live connection test is not done. I would not claim more.
- *What would you do next?* Live openTCS with JDK 21; a labelled baseline dataset and IsolationForest; a smaller or GPU-backed model for faster answers; authentication and roles; load testing.
