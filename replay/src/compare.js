// Runs the same recording twice, from scratch, with no operator actions. The visitor's own run is never touched.
import { ALTERNATIVE_WARNING_C, DEFAULT_WARNING_C } from './rules.js';
import { Run } from './simulation.js';

export function summarise(fixture, warningC) {
  const run = new Run(fixture, warningC);
  run.advanceTo(fixture.durationSeconds);
  const { evaluations, evidence, incidents } = run.viewAt();
  const firstWarning = evaluations[0]?.second ?? null;
  const firstCritical = evaluations.find(e => e.results.some(r => r.metric === 'motorTemperatureC' && r.severity === 'CRITICAL'))?.second ?? null;
  return {
    warningC, firstWarning, firstCritical,
    warningTime: firstWarning === null || firstCritical === null ? null : firstCritical - firstWarning,
    qualifyingEvaluations: evaluations.length, storedEvidence: evidence.length, incidentsOpened: incidents.length
  };
}

export function compare(fixture) {
  const original = summarise(fixture, DEFAULT_WARNING_C);
  const alternative = summarise(fixture, ALTERNATIVE_WARNING_C);
  return { original, alternative, takeaway: takeaway(original, alternative) };
}

const WORDS = ['no', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten'];
const plural = (n, one) => `${one}${n === 1 ? '' : 's'}`;

export function takeaway(a, b) {
  const extra = b.qualifyingEvaluations - a.qualifyingEvaluations;
  const readings = `${WORDS[Math.abs(extra)] ?? Math.abs(extra)} ${extra < 0 ? 'fewer' : 'extra'} flagged ${plural(Math.abs(extra), 'reading')}`;
  let first;
  if (a.firstWarning === null && b.firstWarning === null) first = 'Neither setting raised a warning.';
  else if (a.firstWarning === null) first = `Only this setting raised a warning, with ${readings}.`;
  else if (b.firstWarning === null) first = `This setting raised no warning, with ${readings}.`;
  else {
    const gain = a.firstWarning - b.firstWarning;
    const time = gain === 0 ? 'no additional warning' : `${Math.abs(gain)} ${plural(Math.abs(gain), 'second')} ${gain > 0 ? 'of additional' : 'less'} warning`;
    first = `This setting gave ${time} and ${readings}.`;
  }
  let critical;
  if (a.firstCritical === null && b.firstCritical === null) critical = 'The vehicle did not reach critical temperature in either run.';
  else if (a.firstCritical === b.firstCritical) critical = 'The vehicle reached critical temperature at the same time.';
  else critical = 'The two runs did not reach critical temperature at the same time.';
  return `${first} ${critical}`;
}
