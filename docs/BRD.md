# OpsPilot AI: Business Requirements Document (BRD)

| | |
|---|---|
| Version | 1.0 (retrospective baseline of the MVP built in five days) |
| Date | 2026-10-02 |
| Status | Draft for review |
| Source of truth for build facts | `docs/*` in this repository |

> **Scope honesty.** OpsPilot AI is a local-first portfolio demonstration of an operations tool for an automated warehouse. It is **not** a WMS/WES, has no live equipment connection, uses **synthetic** telemetry, and has no authentication. This BRD states the business need the demo addresses, and separates what is delivered (Section 8) from what a production product would additionally require (Section 9).

## 1. Purpose
Define the business problem, goals, users, scope and requirements for an operations dashboard that helps a small team monitor an automated vehicle (AMR) fleet, detect abnormal equipment behaviour with explanations, manage the resulting incidents, and get evidence-based investigation help from an AI assistant.

## 2. Background and problem statement
Automated warehouses generate continuous equipment and transport data. Operations teams typically face:
- Fragmented views: transport status, equipment health and incident handling live in different tools.
- Alert noise: repeated threshold breaches produce many alerts instead of one actionable incident.
- Slow, tribal-knowledge investigation: finding the relevant readings and procedure takes time.
- Low trust in "black-box" AI: operators will not act on unexplained or unverifiable recommendations.

## 3. Business objectives
| ID | Objective | Success measure (demo scale) |
|---|---|---|
| BO-1 | One consolidated operational view of fleet status | Fleet KPIs, map, tasks and incident activity on one screen |
| BO-2 | Detect abnormal equipment behaviour early and explain why | Each anomaly carries a plain-language reason and links to its source reading |
| BO-3 | Turn repeated anomalies into one managed incident per asset | Repeats increment a counter; no incident flood |
| BO-4 | Provide an auditable incident process | Every action recorded in an append-only history |
| BO-5 | Speed up investigation without sacrificing trust | AI answers cite retrievable records; unsupported references are removed |
| BO-6 | Never present uncertain or simulated data as real | Data source and mode labelled on every screen; unavailable values shown as Unavailable |

## 4. Stakeholders and users
| Role | Interest | In this MVP |
|---|---|---|
| Warehouse operations operator | Monitor fleet, handle incidents, ask questions | Primary user (single, unauthenticated operator) |
| Shift / operations supervisor | Overview, incident status, audit trail | Same screens |
| Maintenance engineer | Telemetry trends, anomaly evidence | Equipment screen |
| IT / platform owner | Maintainability, integration, security | Reviews architecture docs |
| Programme / hiring reviewer | Evidence of end-to-end delivery and honest scoping | Demo audience |

## 5. Scope
**In scope (delivered):** fleet overview dashboard; telemetry ingestion, validation and charts; rule-based anomaly detection with explanations; incident lifecycle with audit trail; read-only evidence-grounded AI copilot; demo scenario control; health reporting; synthetic data generation; transport adapter abstraction.

**Out of scope for the MVP:** live equipment or openTCS connection (adapter written, not run live); issuing commands to equipment; user authentication, roles and permissions; multi-site / multi-tenant operation; notifications (email/SMS/chat); data import/export; ML anomaly models; mobile apps; load/scale targets.

## 6. Assumptions, constraints, dependencies
- Runs on a single Windows laptop; PostgreSQL, Python and Ollama installed locally; no paid external services.
- Detection thresholds are simulation assumptions, not manufacturer limits.
- The local 3B model is slow on CPU (measured about 2.5 to 4 minutes per answer) and can be vague.
- Transport data is simulated until a live openTCS kernel (web API v8, needs JDK 21) is connected.
- Telemetry beyond openTCS (motor temperature, vibration) would come from equipment sensors or a data platform in production.

## 7. Business requirements
Priority: M = must, S = should, C = could. Status: **Done**, **Partial**, **Not done**.

### 7.1 Monitoring
| ID | Requirement | Pri | Status |
|---|---|---|---|
| BR-01 | Show total/active equipment, active and completed transport orders, active incidents and recent anomalies | M | Done |
| BR-02 | Show a schematic map with vehicle positions and a vehicle status table | S | Done (demo layout) |
| BR-03 | Show transport tasks with their source labelled | M | Done |
| BR-04 | Show charts of temperature, battery, task duration and vibration per vehicle, over selectable history | M | Done |
| BR-05 | Make stale data and lost connection visible rather than silently showing old values | M | Done |

### 7.2 Anomaly detection
| ID | Requirement | Pri | Status |
|---|---|---|---|
| BR-10 | Detect threshold breaches, repeated task delays and sudden deviations from recent behaviour | M | Done |
| BR-11 | Every anomaly shows severity, observed value, limit/baseline and a human-readable explanation | M | Done |
| BR-12 | Anomaly results must be traceable to the reading that caused them | M | Done |
| BR-13 | Detection must keep working when the AI assistant is unavailable | M | Done |
| BR-14 | ML-based detection | C | Not done (deliberately deferred) |

### 7.3 Incident management
| ID | Requirement | Pri | Status |
|---|---|---|---|
| BR-20 | Open at most one active incident per asset; count repeat occurrences | M | Done |
| BR-21 | Support the lifecycle Open, Acknowledged, Investigating, Resolved, Closed with no skipped steps | M | Done |
| BR-22 | Require resolution notes to resolve; allow comments until closed | M | Done |
| BR-23 | Keep an append-only audit history of every action (who, when, from/to state) | M | Done |
| BR-24 | Incident actions must never send commands to equipment | M | Done |
| BR-25 | Identify and authenticate the acting user | S (production) | Not done |

### 7.4 AI copilot
| ID | Requirement | Pri | Status |
|---|---|---|---|
| BR-30 | Answer operator questions about an incident, a vehicle or the fleet | M | Done |
| BR-31 | Answers use only stored records; each claim cites a retrievable record | M | Done |
| BR-32 | Separate observed facts from hypotheses; always show limitations | M | Done |
| BR-33 | State clearly when evidence is insufficient instead of guessing | M | Done |
| BR-34 | Degrade gracefully when the AI is unavailable, slow or cancelled | M | Done |
| BR-35 | Be read-only: no action on equipment, incidents or configuration | M | Done |
| BR-36 | Run without sending data to external services | S | Done (local model) |
| BR-37 | Acceptable response time | S | Partial (156 to 207 s measured on laptop CPU) |

### 7.5 Integration, trust and operations
| ID | Requirement | Pri | Status |
|---|---|---|---|
| BR-40 | Label data mode (DEMO vs live) and source on every screen | M | Done |
| BR-41 | Integrate with openTCS for vehicles and transport orders | S | Partial (adapter written, never run live) |
| BR-42 | Report system health (database, transport, detector, AI) | S | Done |
| BR-43 | Allow a repeatable demonstration through controllable scenarios | S | Done (Development only) |
| BR-44 | Role-based access, SSO, tenant separation | S (production) | Not done |

## 8. Business rules
1. WARNING or higher severity opens or updates an incident; INFO-level results do not.
2. A resolved incident triggers a 120 s cooldown before a new incident may open for the same asset.
3. Telemetry is stale after 15 s without data.
4. Detection limits are labelled as simulation assumptions wherever shown.
5. The AI may not state confirmed root causes; possible causes are hypotheses.

## 9. Gaps to production (not delivered)
Authentication and RBAC, secrets management, live telemetry/openTCS verification, alert notifications, high availability, retention and compliance policy, performance and load validation, calibrated thresholds from real data, AI quality evaluation set, and operational runbooks.

## 10. Risks
| Risk | Impact | Mitigation |
|---|---|---|
| Synthetic demo mistaken for a real product | Credibility | DEMO MODE badges, README and docs state limits |
| Thresholds do not reflect real equipment | False/missed alerts | Labelled assumptions; calibrate on real data before use |
| Small local model gives vague or wrong text | Operator misled | Citations validated, hypotheses labelled, records one click away |
| AI latency too high for live operations | Poor usability | One question at a time, timer, cancel; faster hardware/model |
| No authentication | Unsafe if exposed | Loopback binding; documented as local-only |

## 11. Acceptance criteria (demo level)
- Dashboard shows five vehicles with live-updating readings and DEMO MODE label.
- Applying the Warning scenario to AMR-004 yields explained anomalies within about 15 s and one incident.
- Acknowledge, investigate and comment actions appear in the audit timeline; the database rejects updates/deletes of history.
- A copilot answer for the incident shows observations, hypotheses, checks and valid evidence references; stopping the AI service yields an "unavailable" message and no invented answer.
- All of the above reproducible from the documented demo script.

## 12. Traceability
Business objective to requirement: BO-1: BR-01..05; BO-2: BR-10..13; BO-3: BR-20; BO-4: BR-21..24; BO-5: BR-30..37; BO-6: BR-05, BR-40..41.
Requirement to technical design: see TRD Section 12.
