// Browser copy of the threshold, storage and grouping rules in python-ai/app/anomaly.py,
// AnomalyPersistencePolicy.cs and IncidentPolicy.Decide. tests/expected.json holds all three to the same results.
// All limits are simulation assumptions, not manufacturer limits.
import { METRICS } from './fixture.js';

export const DEFAULT_WARNING_C = 70;
export const ALTERNATIVE_WARNING_C = 65;
export const SUPPRESSION_SECONDS = 60;
export const COOLDOWN_SECONDS = 120;
const RANK = { WARNING: 1, CRITICAL: 2 };
export const rank = severity => RANK[severity] ?? 0;

export const limitsFor = (warningC = DEFAULT_WARNING_C) => ({
  motorTemperatureC: { warning: warningC, critical: 85 },
  stopRetryCount: { warning: 3, critical: 6 }
});

/** All results for one reading, critical first. A missing value is skipped; zero is a real value. */
export function evaluateSample(sample, limits) {
  const results = [];
  for (const [metric, { label, unit }] of Object.entries(METRICS)) {
    const value = sample[metric];
    if (value === null || value === undefined) continue;
    const { warning, critical } = limits[metric];
    if (value < warning) continue;
    const severity = value >= critical ? 'CRITICAL' : 'WARNING';
    const limit = severity === 'CRITICAL' ? critical : warning;
    results.push({
      metric, method: 'threshold', severity, value, limit,
      explanation: `${label} ${value} ${unit} is at or above the ${severity.toLowerCase()} limit of ${limit} ${unit} (simulation assumption).`
    });
  }
  return results.sort((a, b) => rank(b.severity) - rank(a.severity));
}

/** `last` is the newest stored result for the same vehicle, metric and method. */
export const shouldStore = (last, severity, second) =>
  !last || rank(severity) > rank(last.severity) || second - last.second >= SUPPRESSION_SECONDS;

export function decide(hasActiveIncident, lastResolvedSecond, second) {
  if (hasActiveIncident) return 'UPDATE';
  return lastResolvedSecond !== null && second - lastResolvedSecond < COOLDOWN_SECONDS ? 'COOLDOWN' : 'CREATE';
}
