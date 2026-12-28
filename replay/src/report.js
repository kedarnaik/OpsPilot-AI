import { COOLDOWN_SECONDS, SUPPRESSION_SECONDS } from './rules.js';

/** Plain data for the on-screen summary and the JSON download. `comparison` is null until the recording has ended. */
export function buildReport(run, comparison) {
  const { fixture } = run;
  return {
    simulatedData: true,
    notice: 'Simulated data. No real vehicle was monitored or repaired. All limits are simulation assumptions.',
    recording: { id: fixture.id, title: fixture.title, version: fixture.version },
    settings: { limits: run.limits, evidenceSuppressionSeconds: SUPPRESSION_SECONDS, incidentCooldownSeconds: COOLDOWN_SECONDS },
    incidents: run.viewAt().incidents.map(i => ({
      id: i.id, vehicle: i.vehicleId, state: i.status, peakSeverity: i.severity, openedSecond: i.openedSecond, occurrences: i.occurrences,
      evidence: i.evidence.map(({ id, second, sampleId, metric, method, severity, value, limit }) => ({ id, second, sampleId, metric, method, severity, value, limit })),
      timeline: i.activities.map(({ second, activity, actor, from, to, comment }) => ({ second, activity, actor, from, to, comment })),
      resolutionNote: i.resolutionNote
    })),
    comparison
  };
}
