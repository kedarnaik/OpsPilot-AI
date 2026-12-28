// Loads a recording and refuses anything malformed, so bad data can never look like a healthy fleet.
export const FIXTURE_VERSION = 1;
export const LOCATIONS = Object.freeze({
  receiving: 'Receiving', 'storage-a': 'Storage A', 'storage-b': 'Storage B', picking: 'Picking',
  packing: 'Packing', dispatch: 'Dispatch', charging: 'Charging'
});
export const METRICS = Object.freeze({
  motorTemperatureC: Object.freeze({ label: 'Motor temperature', unit: '°C', fixtureUnit: 'C', min: -20, max: 200 }),
  stopRetryCount: Object.freeze({ label: 'Stop/retry count', unit: 'stops', fixtureUnit: 'stops/retries', min: 0, max: 1000, integer: true })
});

export class FixtureError extends Error {}

const need = (ok, message) => { if (!ok) throw new FixtureError(message); };
const isObject = x => x !== null && typeof x === 'object' && !Array.isArray(x);
const isText = x => typeof x === 'string' && x.trim() !== '';

function deepFreeze(x) {
  if (x !== null && typeof x === 'object') { Object.values(x).forEach(deepFreeze); Object.freeze(x); }
  return x;
}

export function validateFixture(data) {
  need(isObject(data), 'The recording is not a JSON object.');
  need(data.version === FIXTURE_VERSION, `Unsupported recording version: ${data.version}. Expected ${FIXTURE_VERSION}.`);
  need(isText(data.id) && isText(data.title), 'The recording needs an id and a title.');
  need(data.simulated === true, 'The recording is not marked as simulated.');
  need(Number.isInteger(data.stepSeconds) && data.stepSeconds > 0, 'stepSeconds must be a positive whole number.');
  need(Number.isInteger(data.durationSeconds) && data.durationSeconds > 0, 'durationSeconds must be a positive whole number.');
  need(isObject(data.units), 'The recording has no units.');
  for (const [metric, m] of Object.entries(METRICS)) need(data.units[metric] === m.fixtureUnit, `Unexpected unit for ${metric}: ${data.units[metric]}.`);
  need(Array.isArray(data.vehicles) && data.vehicles.length > 0, 'The recording has no vehicles.');

  const vehicleIds = new Set(), sampleIds = new Set();
  const expected = data.durationSeconds / data.stepSeconds + 1;
  for (const v of data.vehicles) {
    need(isObject(v) && /^AMR-\d{3}$/.test(v.id), `Invalid vehicle id: ${v?.id}.`);
    need(!vehicleIds.has(v.id), `Vehicle ${v.id} appears twice.`);
    vehicleIds.add(v.id);
    need(Object.hasOwn(LOCATIONS, v.location), `${v.id} has an unknown location: ${v.location}.`);
    need(Array.isArray(v.samples) && v.samples.length === expected, `${v.id} should have ${expected} samples.`);
    v.samples.forEach((s, i) => {
      need(isObject(s) && isText(s.id), `${v.id} has a sample without an id.`);
      need(!sampleIds.has(s.id), `Sample id ${s.id} appears twice.`);
      sampleIds.add(s.id);
      need(s.second === i * data.stepSeconds, `Sample ${s.id} is out of order.`);
      for (const [metric, m] of Object.entries(METRICS)) {
        const value = s[metric];
        need(value !== undefined, `Sample ${s.id} does not state ${metric}. Use null for a missing reading.`);
        if (value === null) continue;
        need(Number.isFinite(value) && value >= m.min && value <= m.max && (!m.integer || Number.isInteger(value)), `Sample ${s.id} has an invalid ${metric}: ${value}.`);
      }
    });
  }
  return deepFreeze(data);
}

export async function loadFixture(id) {
  let response;
  try { response = await fetch(`fixtures/${id}.json`); } catch { throw new FixtureError('The recording could not be loaded.'); }
  need(response.ok, `The recording could not be loaded (HTTP ${response.status}).`);
  let data;
  try { data = await response.json(); } catch { throw new FixtureError('The recording is not valid JSON.'); }
  return validateFixture(data);
}
