# Fault Replay

A static page in `replay/` that replays recorded, **simulated** readings for five vehicles. It has no backend, database,
model, login or analytics, and makes no requests outside its own folder. Notes stay in memory until you download the report.

## Run it
See [the README](../README.md#fault-replay). Opening `index.html` as a file does not work, because browsers block modules there.

## Publish it
The `publish-replay` workflow puts only the built page on GitHub Pages. It runs only when started by hand on `main`, and tests the page first.
1. In **Settings > Pages**, set the source to **GitHub Actions** (once).
2. In **Actions > publish-replay**, choose **Run workflow** on `main`.
3. Open the URL shown by the `deploy` job and check it before linking to it.

To take the page down, choose **Unpublish site** in **Settings > Pages**.

## Scenarios
| Scenario | What happens on AMR-004 | Result at the 70°C warning |
|---|---|---|
| Developing fault (60 s) | Warning at 00:15, critical at 00:20, stop warning at 00:25, then recovery | 7 flagged readings, 3 stored evidence records, 1 incident |
| Alert storm (20 s) | Three temperature warnings, then a stop warning | 4 flagged readings, 2 stored evidence records, 1 incident |

The other four vehicles stay normal. Recovery is part of the recording; it is not caused by anything the operator does.

## Rules it shares with the app
- Limits: temperature 70°C warning and 85°C critical; stops 3 warning and 6 critical. All are simulation assumptions.
- A repeat of the same vehicle, metric and method is stored again only after 60 seconds or if severity rises. Every flagged reading still adds one occurrence.
- Any warning or critical reading on a vehicle joins that vehicle's active incident. Grouping does not mean a shared cause.
- After an incident is resolved, a new one can open from 120 seconds later, even if it was closed in between.
- Incident steps, required resolution notes and comment rules match `IncidentWorkflow` and `IncidentService`.

## What-if comparison
When the recording ends, the page runs the same readings twice from scratch, at 70°C and at 65°C. Your own run is not changed.

| Measure | 70°C | 65°C |
|---|---|---|
| First warning | 00:15 | 00:10 |
| First critical temperature | 00:20 | 00:20 |
| Warning time before critical | 5 s | 10 s |
| Flagged readings | 7 | 8 |
| Stored evidence | 3 | 3 |
| Incidents opened | 1 | 1 |

This compares alert timing on one recording. It says nothing about downtime, safety, cost or prevention.

## How it differs from the full app
| Full app | Fault Replay |
|---|---|
| Rules run in Python and C# | Rules are copied in JavaScript (`src/rules.js`, `src/workflow.js`) |
| Readings arrive live and are stored in PostgreSQL | Readings come from a JSON file; nothing is stored |
| Thresholds, repeated-delay and rolling-baseline detection | Thresholds only |
| Optional local AI answers from stored evidence | Shown as unavailable |

## How the copies are kept in step
`replay/tests/expected.json` holds reviewed results and `replay/fixtures/transitions.json` holds all 20 status and action pairs.
Python runs its real detector against the results. C# runs its real services against both files, with detector answers taken
from the reviewed results. JavaScript runs against both. No implementation reads either file, and neither is copied into the built page.
If a rule changes in one language, that language's test fails until the shared file and the other copies are updated.
