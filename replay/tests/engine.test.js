import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { compare, summarise, takeaway } from '../src/compare.js';
import { FixtureError, validateFixture } from '../src/fixture.js';
import { Player } from '../src/player.js';
import { buildReport } from '../src/report.js';
import { evaluateSample, limitsFor, shouldStore } from '../src/rules.js';
import { Run } from '../src/simulation.js';
import { addComment, applyAction } from '../src/workflow.js';

const read = path => JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'));
const fixture = id => validateFixture(read(`../fixtures/${id}.json`));
const expected = read('./expected.json');
const table = read('../fixtures/transitions.json');
const finished = (f, warningC) => { const r = new Run(f, warningC); r.advanceTo(f.durationSeconds); return r; };
const by = { actor: 'Tester', note: 'checked', second: 60 };

for (const e of expected.runs) test(`${e.fixture} at ${e.warningC} matches the reviewed results`, () => {
  const { evaluations, evidence, incidents } = finished(fixture(e.fixture), e.warningC).viewAt();
  assert.deepEqual(evaluations.flatMap(v => v.results.map(r => ({ second: v.second, metric: r.metric, severity: r.severity, value: r.value, limit: r.limit }))), e.detections);
  assert.ok(evaluations.every(v => v.vehicleId === expected.vehicle));
  assert.deepEqual(evidence.map(({ second, metric, severity }) => ({ second, metric, severity })), e.storedEvidence);
  assert.equal(incidents.length, e.incidentsOpened);
  assert.equal(incidents[0].occurrences, e.qualifyingEvaluations);
  assert.equal(incidents[0].severity, e.peakSeverity);
  assert.equal(incidents[0].activities.filter(a => a.activity === 'SEVERITY_ESCALATED').length, e.peakSeverity === 'CRITICAL' ? 1 : 0);
  const s = summarise(fixture(e.fixture), e.warningC);
  assert.deepEqual([s.firstWarning, s.firstCritical], [e.firstWarningS, e.firstCriticalS]);
});

test('the shared table covers all 20 pairs and matches this workflow', () => {
  assert.equal(new Set(table.transitions.map(t => `${t.from}/${t.action}`)).size, 20);
  assert.equal(table.transitions.filter(t => t.allowed).length, 4);
  for (const t of table.transitions) {
    const { entry, error } = applyAction(t.from, t.action, 'Tester', 'a note');
    assert.equal(Boolean(entry), t.allowed, `${t.from}/${t.action}`);
    assert.equal(entry?.to ?? t.from, t.next);
    assert.equal(Boolean(error), !t.allowed);
  }
  for (const c of table.comments) assert.equal(Boolean(addComment(c.from, 'Tester', 'seen').entry), c.allowed, c.from);
});

test('blank and overlong text is rejected', () => {
  assert.match(applyAction('INVESTIGATING', 'resolve', '', '   ').error, /notes are required/);
  assert.match(addComment('OPEN', '', ' ').error, /required/);
  assert.match(addComment('OPEN', '', 'x'.repeat(2001)).error, /2000/);
  assert.match(addComment('OPEN', 'x'.repeat(65), 'hi').error, /64/);
  assert.equal(addComment('OPEN', '  ', 'hi').entry.actor, 'operator');
});

test('a rejected action leaves the run unchanged', () => {
  const run = finished(fixture('motor-fault'));
  const before = JSON.stringify(run.viewAt());
  assert.ok(run.act('INC-001', 'close', by).error);
  assert.ok(run.act('INC-999', 'acknowledge', by).error);
  assert.equal(JSON.stringify(run.viewAt()), before);
});

test('limits are inclusive, and missing is not zero', () => {
  const severity = (t, w) => evaluateSample({ motorTemperatureC: t, stopRetryCount: 0 }, limitsFor(w))[0]?.severity;
  for (const w of [65, 70]) assert.deepEqual([w - 0.1, w, 84.9, 85].map(t => severity(t, w)), [undefined, 'WARNING', 'WARNING', 'CRITICAL']);
  assert.deepEqual(evaluateSample({ motorTemperatureC: null, stopRetryCount: null }, limitsFor()), []);

  const data = read('../fixtures/motor-fault.json');
  data.vehicles[0].samples[0].motorTemperatureC = null;
  data.vehicles[1].samples[0].motorTemperatureC = 0;
  Object.assign(data.vehicles[2].samples[0], { motorTemperatureC: null, stopRetryCount: null });
  const run = new Run(validateFixture(data));
  run.advanceTo(0);
  const [missing, zero, silent] = run.viewAt().vehicles;
  assert.deepEqual([missing.sample.motorTemperatureC, zero.sample.motorTemperatureC], [null, 0]);
  assert.deepEqual([missing.status, zero.status, silent.status], ['NORMAL', 'NORMAL', 'NO DATA']);
});

test('repeats are stored again only after 60 seconds or on escalation', () => {
  const last = { severity: 'WARNING', second: 0 };
  assert.deepEqual([shouldStore(null, 'WARNING', 0), shouldStore(last, 'WARNING', 59), shouldStore(last, 'WARNING', 60), shouldStore(last, 'CRITICAL', 5)], [true, false, true, true]);
});

test('a stop warning on another vehicle opens its own incident', () => {
  const data = read('../fixtures/alert-storm.json');
  const stops = id => data.vehicles.find(v => v.id === id).samples[4];
  stops('AMR-004').stopRetryCount = 0;
  stops('AMR-002').stopRetryCount = 4;
  const { incidents } = finished(validateFixture(data)).viewAt();
  assert.deepEqual(incidents.map(i => [i.id, i.vehicleId, i.occurrences]), [['INC-001', 'AMR-004', 3], ['INC-002', 'AMR-002', 1]]);
});

test('cooldown runs from the resolution, not from closing', () => {
  const run = new Run(fixture('motor-fault'));
  const hot = second => ({ id: `T${second}`, second, motorTemperatureC: 72, stopRetryCount: 0 });
  run.ingest('AMR-004', hot(0));
  for (const action of ['acknowledge', 'investigate', 'resolve']) assert.deepEqual(run.act('INC-001', action, { ...by, second: 0 }), {});
  run.act('INC-001', 'close', { ...by, second: 100 });
  run.ingest('AMR-004', hot(119));
  assert.equal(run.viewAt().incidents.length, 1);
  run.ingest('AMR-004', hot(120));
  assert.equal(run.viewAt().incidents.length, 2);
});

test('playback speed and repeated play never change or repeat results', () => {
  const results = [1, 2, 5].map(speed => {
    const player = new Player(new Run(fixture('motor-fault')));
    player.speed = speed;
    player.play(); player.play();
    for (let i = 0; i < 1000 && player.playing; i++) player.tick(speed === 5 ? 3700 : 100);
    assert.ok(player.ended);
    player.play(); player.tick(5000); player.step();
    return JSON.stringify(player.run.viewAt());
  });
  assert.equal(results[0], JSON.stringify(finished(fixture('motor-fault')).viewAt()));
  assert.equal(new Set(results).size, 1);
});

test('pause freezes time and step moves one sample', () => {
  const player = new Player(new Run(fixture('motor-fault')));
  player.play(); player.tick(7000); player.pause(); player.tick(60000);
  assert.equal(player.position, 7);
  player.step();
  assert.equal(player.position, 10);
});

test('looking back shows only the past and keeps later notes', () => {
  const run = finished(fixture('motor-fault'));
  run.act('INC-001', 'acknowledge', by);
  run.comment('INC-001', by);
  const latest = JSON.stringify(run.viewAt());
  const past = run.viewAt(15);
  assert.deepEqual([past.incidents[0].status, past.incidents[0].severity, past.incidents[0].occurrences], ['OPEN', 'WARNING', 1]);
  assert.equal(past.vehicles[3].samples.length, 4);
  assert.equal(run.viewAt(10).incidents.length, 0);
  assert.equal(JSON.stringify(run.viewAt()), latest);
});

test('the comparison is derived, repeatable and leaves the live run alone', () => {
  const f = fixture('motor-fault');
  const run = finished(f);
  run.act('INC-001', 'acknowledge', by);
  const before = JSON.stringify(run.viewAt());
  const c = compare(f);
  assert.deepEqual(Object.values(c.original), [70, 15, 20, 5, 7, 3, 1]);
  assert.deepEqual(Object.values(c.alternative), [65, 10, 20, 10, 8, 3, 1]);
  assert.equal(c.takeaway, 'This setting gave 5 seconds of additional warning and one extra flagged reading. The vehicle reached critical temperature at the same time.');
  assert.deepEqual(compare(f), c);
  assert.equal(JSON.stringify(run.viewAt()), before);
});

test('missing crossings are stated, not guessed', () => {
  const storm = compare(fixture('alert-storm'));
  assert.deepEqual([storm.original.firstCritical, storm.original.warningTime], [null, null]);
  assert.match(storm.takeaway, /no additional warning and no extra flagged readings\. The vehicle did not reach critical/);
  const none = { firstWarning: null, firstCritical: null, qualifyingEvaluations: 0 };
  assert.match(takeaway(none, none), /^Neither setting raised a warning\./);
  assert.match(takeaway(none, { ...none, firstWarning: 10, qualifyingEvaluations: 1 }), /^Only this setting/);
});

test('the report carries the whole investigation', () => {
  const run = finished(fixture('motor-fault'));
  for (const action of ['acknowledge', 'investigate', 'resolve', 'close']) run.act('INC-001', action, by);
  const report = JSON.parse(JSON.stringify(buildReport(run, compare(run.fixture))));
  const [incident] = report.incidents;
  assert.ok(report.simulatedData);
  assert.equal(report.recording.version, 1);
  assert.deepEqual([incident.vehicle, incident.state, incident.peakSeverity, incident.occurrences, incident.resolutionNote], ['AMR-004', 'CLOSED', 'CRITICAL', 7, 'checked']);
  assert.deepEqual(incident.evidence.map(e => [e.id, e.value]), [['EV-AMR-004-S03-TEMP', 72], ['EV-AMR-004-S04-TEMP', 87], ['EV-AMR-004-S05-STOPS', 4]]);
  assert.deepEqual(incident.timeline.map(t => t.activity), ['CREATED', 'SEVERITY_ESCALATED', 'ACKNOWLEDGED', 'INVESTIGATION_STARTED', 'RESOLVED', 'CLOSED']);
  assert.equal(report.comparison.alternative.warningC, 65);
});

test('fixtures cannot be changed once loaded', () => {
  const f = fixture('motor-fault');
  assert.throws(() => { f.vehicles[0].samples[0].motorTemperatureC = 99; }, TypeError);
});

const broken = {
  'wrong version': [d => { d.version = 2; }, /version/],
  'not simulated': [d => { d.simulated = false; }, /simulated/],
  'wrong unit': [d => { d.units.motorTemperatureC = 'F'; }, /unit/],
  'no vehicles': [d => { d.vehicles = []; }, /no vehicles/],
  'repeated vehicle': [d => { d.vehicles[1].id = 'AMR-001'; }, /twice/],
  'unknown location': [d => { d.vehicles[0].location = 'toString'; }, /location/],
  'repeated sample': [d => { d.vehicles[1].samples[0].id = d.vehicles[0].samples[0].id; }, /twice/],
  'wrong order': [d => { d.vehicles[0].samples.reverse(); }, /order/],
  'too few samples': [d => { d.vehicles[0].samples.pop(); }, /should have/],
  'unstated reading': [d => { delete d.vehicles[0].samples[0].stopRetryCount; }, /Use null/],
  'text as a number': [d => { d.vehicles[0].samples[0].motorTemperatureC = '72'; }, /invalid/],
  'implausible value': [d => { d.vehicles[0].samples[0].motorTemperatureC = 900; }, /invalid/]
};
for (const [name, [damage, message]] of Object.entries(broken)) test(`fixture check: ${name}`, () => {
  const data = read('../fixtures/motor-fault.json');
  damage(data);
  assert.throws(() => validateFixture(data), e => e instanceof FixtureError && message.test(e.message));
});
test('fixture check: not an object', () => assert.throws(() => validateFixture(null), FixtureError));
