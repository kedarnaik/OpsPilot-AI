// One run is an append-only list of events. Everything shown, including a rewound view, is derived from it,
// so looking back can never repeat an alert or lose an operator's notes.
import { decide, evaluateSample, limitsFor, rank, shouldStore, DEFAULT_WARNING_C } from './rules.js';
import { addComment, applyAction, isActive } from './workflow.js';

const EVIDENCE_NAME = { motorTemperatureC: 'TEMP', stopRetryCount: 'STOPS' };

export class Run {
  #events = [];
  #processed = -1; // second of the newest sample already evaluated

  constructor(fixture, warningC = DEFAULT_WARNING_C) {
    this.fixture = fixture;
    this.warningC = warningC;
    this.limits = limitsFor(warningC);
  }

  /** Evaluates each sample up to `second` once, in time order. */
  advanceTo(second) {
    const count = this.fixture.vehicles[0].samples.length;
    for (let i = 0; i < count; i++) {
      const at = this.fixture.vehicles[0].samples[i].second;
      if (at <= this.#processed || at > second) continue;
      for (const v of this.fixture.vehicles) this.ingest(v.id, v.samples[i]);
      this.#processed = at;
    }
  }

  ingest(vehicleId, sample) {
    const { second } = sample;
    const results = evaluateSample(sample, this.limits);
    if (results.length === 0) return;
    const severity = results[0].severity;
    const before = this.viewAt().incidents.filter(i => i.vehicleId === vehicleId);
    const active = before.find(i => isActive(i.status));
    const resolved = before.map(i => i.resolvedSecond).filter(s => s !== null);
    const decision = decide(Boolean(active), resolved.length ? Math.max(...resolved) : null, second);
    const incidentId = decision === 'CREATE'
      ? `INC-${String(this.viewAt().incidents.length + 1).padStart(3, '0')}` : active?.id ?? null;

    this.#add({ type: 'evaluation', second, vehicleId, sampleId: sample.id, results, severity, decision, incidentId });
    for (const r of results) {
      const last = this.#events.findLast(e => e.type === 'evidence' && e.vehicleId === vehicleId && e.metric === r.metric && e.method === r.method);
      if (shouldStore(last, r.severity, second))
        this.#add({ type: 'evidence', second, id: `EV-${sample.id}-${EVIDENCE_NAME[r.metric]}`, vehicleId, sampleId: sample.id, incidentId, ...r });
    }
    if (decision === 'CREATE')
      this.#system(incidentId, second, 'CREATED', 'Opened automatically from detected anomalies.', 'OPEN');
    else if (active && rank(severity) > rank(active.severity))
      this.#system(incidentId, second, 'SEVERITY_ESCALATED', `Severity raised from ${active.severity} to ${severity}.`);
  }

  act(incidentId, action, { actor, note, second }) {
    return this.#operator(incidentId, second, status => applyAction(status, action, actor, note));
  }

  comment(incidentId, { actor, note, second }) {
    return this.#operator(incidentId, second, status => addComment(status, actor, note));
  }

  /** The state as it was at `second`. */
  viewAt(second = Infinity) {
    const incidents = new Map();
    const evidence = [], evaluations = [];
    for (const e of this.#events) {
      if (e.second > second) break;
      let incident = incidents.get(e.incidentId);
      if (e.type === 'evaluation') {
        evaluations.push(e);
        if (e.decision === 'CREATE') {
          incident = {
            id: e.incidentId, vehicleId: e.vehicleId, status: 'OPEN', severity: e.severity, openedSecond: e.second,
            occurrences: 0, evidence: [], activities: [], resolutionNote: null, resolvedSecond: null
          };
          incidents.set(incident.id, incident);
        }
        if (!incident) continue;
        incident.occurrences++;
        if (rank(e.severity) > rank(incident.severity)) incident.severity = e.severity;
      } else if (e.type === 'evidence') {
        evidence.push(e);
        incident?.evidence.push(e);
      } else {
        incident.activities.push(e);
        if (e.to) incident.status = e.to;
        if (e.to === 'RESOLVED') { incident.resolutionNote = e.comment; incident.resolvedSecond = e.second; }
      }
    }
    const shownUntil = Math.min(second, this.#processed);
    const vehicles = this.fixture.vehicles.map(v => {
      const samples = v.samples.filter(s => s.second <= shownUntil);
      const sample = samples.at(-1) ?? null;
      const flagged = sample && evaluations.findLast(e => e.sampleId === sample.id);
      const unread = !sample || (sample.motorTemperatureC === null && sample.stopRetryCount === null);
      return { id: v.id, location: v.location, samples, sample, status: flagged?.severity ?? (unread ? 'NO DATA' : 'NORMAL') };
    });
    return { incidents: [...incidents.values()], evidence, evaluations, vehicles };
  }

  #operator(incidentId, second, attempt) {
    const incident = this.viewAt().incidents.find(i => i.id === incidentId);
    if (!incident) return { error: `Incident ${incidentId} not found.` };
    const { entry, error } = attempt(incident.status);
    if (error) return { error };
    this.#add({ type: 'activity', incidentId, second, ...entry });
    return {};
  }

  #system(incidentId, second, activity, comment, to = null) {
    this.#add({ type: 'activity', incidentId, second, activity, actor: 'system', from: null, to, comment });
  }

  #add(event) { this.#events.push(Object.freeze(event)); }
}
