import { stopsChart, temperatureChart } from './charts.js';
import { compare } from './compare.js';
import { fill, h, time } from './dom.js';
import { loadFixture, LOCATIONS, METRICS } from './fixture.js';
import { Player } from './player.js';
import { buildReport } from './report.js';
import { ALTERNATIVE_WARNING_C, DEFAULT_WARNING_C } from './rules.js';
import { Run } from './simulation.js';
import { allowedAction, canComment } from './workflow.js';

const $ = id => document.getElementById(id);
const TICK_MS = 100;
const AREAS = { receiving: [0, 0], 'storage-a': [1, 0], 'storage-b': [2, 0], picking: [3, 0], charging: [0, 1], packing: [2, 1], dispatch: [3, 1] };
const STATES = ['OPEN', 'ACKNOWLEDGED', 'INVESTIGATING', 'RESOLVED', 'CLOSED'];
const words = text => text.charAt(0) + text.slice(1).toLowerCase().replaceAll('_', ' ');
const reading = (metric, value) => value === null ? 'No reading' : `${value} ${METRICS[metric].unit}`;

let player, run, comparison, session;
let past = null;      // the second being looked back at, or null for the latest view
let loading = 0;      // ignores a slow load that a newer one has replaced
let lastTick = 0;

const freshSession = () => ({ vehicle: null, evidence: null, opened: false, flagged: null, savedNotes: 0 });

// ---- loading and starting again ----
async function load(id) {
  const ticket = ++loading;
  player?.pause();
  $('error').hidden = true;
  try {
    const fixture = await loadFixture(id);
    if (ticket === loading) begin(fixture);
  } catch (e) {
    if (ticket !== loading) return;
    player = null;
    $('replay').hidden = true;
    $('errorText').textContent = e.message;
    $('error').hidden = false;
  }
}

function begin(fixture) {
  run = new Run(fixture);
  player = new Player(run);
  player.speed = Number($('speed').value);
  comparison = null;
  past = null;
  session = freshSession();
  $('note').value = '';
  $('workError').textContent = '';
  document.querySelector('input[name=limit][value="70"]').checked = true;
  $('length').textContent = fixture.durationSeconds;
  $('scrub').max = fixture.durationSeconds;
  $('scrub').step = fixture.stepSeconds;
  $('end').textContent = time(fixture.durationSeconds);
  $('replay').hidden = false;
  render();
}

const noteCount = () => run.viewAt().incidents.flatMap(i => i.activities).filter(a => a.actor !== 'system' && a.comment).length;
const hasUnsavedNotes = () => Boolean(player) && ($('note').value.trim() !== '' || noteCount() > session.savedNotes);

/** Runs `next` straight away, or after the visitor agrees to lose their notes. */
function discardThen(next, cancelled) {
  if (!hasUnsavedNotes()) return next();
  player.pause();
  render();
  const dialog = $('confirm');
  dialog.returnValue = 'cancel';
  dialog.addEventListener('close', () => dialog.returnValue === 'discard' ? next() : cancelled?.(), { once: true });
  dialog.showModal();
}

// ---- drawing ----
const lastSample = () => Math.floor(player.position / run.fixture.stepSeconds) * run.fixture.stepSeconds;

function renderClock() {
  $('time').textContent = time(past ?? player.second);
  $('scrub').value = past ?? lastSample();
  $('scrub').setAttribute('aria-valuetext', time(past ?? lastSample()));
  $('play').textContent = player.playing ? 'Pause' : player.ended ? 'Recording ended' : player.position > 0 ? 'Resume' : 'Start fault replay';
}

function render() {
  const view = run.viewAt(past ?? Infinity);
  const incident = view.incidents.at(-1);
  if (player.ended) comparison ??= compare(run.fixture);
  renderClock();
  $('play').disabled = past !== null || player.ended;
  $('step').disabled = past !== null || player.ended;
  $('past').hidden = past === null;
  $('pastTime').textContent = time(past ?? 0);
  // Rewriting the same text would make screen readers repeat it.
  const next = guide(view, incident);
  if ($('guide').textContent !== next) $('guide').textContent = next;
  renderFleet(view);
  renderVehicle(view);
  renderAlerts(view);
  renderIncident(incident);
  renderWhatIf();
  renderReport();
}

function guide(view, incident) {
  if (past !== null) return 'Looking back. Return to the latest view to carry on.';
  if (player.position === 0 && !player.playing) return 'Start the replay, then select any vehicle to inspect its readings.';
  const ending = player.ended ? ' The recording has ended, but you can still finish.' : '';
  if (!incident) return `No limit has been crossed yet. Which vehicle looks different?${ending}`;
  if (!session.opened) return `An alert has been raised. Select it to see the evidence.${ending}`;
  if (incident.status === 'OPEN') return `Acknowledge the incident to take ownership.${ending}`;
  if (incident.status === 'ACKNOWLEDGED') return `Start the investigation, then compare the temperature and stop history.${ending}`;
  if (incident.status === 'INVESTIGATING') {
    const status = view.vehicles.find(v => v.id === incident.vehicleId).status;
    return status === 'NORMAL'
      ? `The recorded readings are back below their limits. Add a resolution note and resolve the incident.${ending}`
      : `Readings are still above a limit. Keep investigating and record what you find.${ending}`;
  }
  if (incident.status === 'RESOLVED') return `Close the incident when you are ready.${ending}`;
  return player.ended ? 'Incident closed. Read the report, try the earlier warning below, or reset to start again.' : 'Incident closed. Let the recording finish to compare an earlier warning.';
}

const statusTag = status => h('span', { class: `status ${status.toLowerCase().replace(' ', '-')}` }, words(status));

function selectVehicle(id) { session.vehicle = id; render(); }

function renderFleet(view) {
  const svg = h('svg', { viewBox: '0 0 760 330', role: 'img', 'aria-label': 'Warehouse map. The list below gives the same vehicles and readings.' });
  for (const [id, [column, row]] of Object.entries(AREAS)) svg.append(
    h('rect', { class: 'area', x: 5 + column * 190, y: 5 + row * 165, width: 180, height: 155, rx: 8 }),
    h('text', { class: 'area-label', x: 17 + column * 190, y: 28 + row * 165 }, LOCATIONS[id]));
  for (const v of view.vehicles) {
    const [column, row] = AREAS[v.location], cx = 95 + column * 190, cy = 82 + row * 165;
    const state = v.status.toLowerCase().replace(' ', '-');
    svg.append(h('g', { class: `vehicle ${state}${v.id === session.vehicle ? ' selected' : ''}`, 'data-vehicle': v.id, onclick: () => selectVehicle(v.id) },
      h('circle', { class: 'mark', cx, cy, r: 26 }), h('text', { x: cx, y: cy + 6 }, v.id.slice(4)), h('text', { x: cx, y: cy + 50 }, words(v.status))));
  }
  fill($('map'), svg);
  fill($('vehicles'), view.vehicles.map(v => h('li', {},
    h('button', { type: 'button', 'data-key': v.id, 'aria-pressed': String(v.id === session.vehicle), onclick: () => selectVehicle(v.id) },
      h('strong', {}, v.id), h('span', {}, LOCATIONS[v.location]), statusTag(v.status),
      h('span', { class: 'readings' }, `${reading('motorTemperatureC', v.sample?.motorTemperatureC ?? null)} · ${reading('stopRetryCount', v.sample?.stopRetryCount ?? null)}`)))));
}

const severityOf = (view, sampleId, metric) =>
  view.evaluations.find(e => e.sampleId === sampleId)?.results.find(r => r.metric === metric)?.severity ?? null;

function renderVehicle(view) {
  const box = $('vehicle');
  const v = view.vehicles.find(x => x.id === session.vehicle);
  $('vehicleTitle').textContent = v ? `Vehicle ${v.id}` : 'Vehicle';
  if (!v) return fill(box, h('p', { class: 'muted' }, 'Select a vehicle on the map or in the list.'));
  const duration = run.fixture.durationSeconds;
  const points = metric => v.samples.map(s => ({ second: s.second, value: s[metric], severity: severityOf(view, s.id, metric) }));
  const { warning, critical } = run.limits.motorTemperatureC;
  fill(box,
    h('dl', {}, h('dt', {}, 'Status'), h('dd', {}, statusTag(v.status)),
      ...Object.entries(METRICS).flatMap(([metric, m]) => [h('dt', {}, m.label), h('dd', {}, reading(metric, v.sample?.[metric] ?? null))])),
    h('button', { type: 'button', 'data-key': 'flag', disabled: past !== null, onclick: () => { session.flagged = { id: v.id, second: player.second }; render(); } }, `Flag ${v.id} as faulty`),
    h('p', { id: 'flagResult', role: 'status' }, flagResult()),
    h('h3', {}, 'Motor temperature (°C)'),
    temperatureChart(box, {
      points: points('motorTemperatureC'), duration, label: `Motor temperature of ${v.id} so far. Values are in the table below.`,
      limits: [{ value: warning, label: `Warning ${warning}`, kind: 'warning' }, { value: critical, label: `Critical ${critical}`, kind: 'critical' }]
    }),
    h('h3', {}, 'Stops and retries'),
    stopsChart(box, { points: points('stopRetryCount'), limit: run.limits.stopRetryCount.warning, duration, label: `Stops and retries of ${v.id} so far. Values are in the table below.` }),
    h('details', {}, h('summary', { 'data-key': 'readings' }, 'Readings as a table'),
      h('table', {}, h('thead', {}, h('tr', {}, ['Time', 'Temperature', 'Stops'].map(t => h('th', { scope: 'col' }, t)))),
        h('tbody', {}, v.samples.map(s => h('tr', {}, h('td', {}, time(s.second)), h('td', {}, reading('motorTemperatureC', s.motorTemperatureC)), h('td', {}, reading('stopRetryCount', s.stopRetryCount))))))));
}

function flagResult() {
  if (!session.flagged) return '';
  const { id, second } = session.flagged;
  const first = run.viewAt().evidence.find(e => e.vehicleId === id);
  return first
    ? `You found it. You flagged ${id} at ${time(second)}, and its first alert was at ${time(first.second)}.`
    : `You flagged ${id} at ${time(second)}. It has not crossed a limit so far.`;
}

function openEvidence(id) {
  player.pause();
  session.evidence = id;
  session.opened = true;
  session.vehicle = run.viewAt().evidence.find(e => e.id === id).vehicleId;
  render();
  $('evidence').focus({ preventScroll: true });
  $('evidence').scrollIntoView({ block: 'nearest' });
}

function renderAlerts(view) {
  fill($('alerts'), view.evidence.length === 0 ? h('p', { class: 'muted' }, 'No alerts yet.')
    : view.evidence.map(e => h('button', { type: 'button', class: 'alert', 'data-key': e.id, 'aria-pressed': String(e.id === session.evidence), onclick: () => openEvidence(e.id) },
      h('span', {}, `${time(e.second)} · ${METRICS[e.metric].label}`), statusTag(e.severity))));
  const e = view.evidence.find(x => x.id === session.evidence);
  if (!e) return fill($('evidence'));
  const { label } = METRICS[e.metric];
  const facts = {
    Vehicle: e.vehicleId, Time: time(e.second), Value: `${label}: ${reading(e.metric, e.value)}`, Limit: `${reading(e.metric, e.limit)} (${e.severity.toLowerCase()})`,
    Rule: `Fixed ${e.method}`, 'Evidence ID': e.id, 'Sample ID': e.sampleId, Incident: e.incidentId ?? 'None: still in the 120-second cooldown'
  };
  fill($('evidence'), h('h3', {}, 'Selected evidence'),
    h('dl', {}, Object.entries(facts).flatMap(([k, v]) => [h('dt', {}, k), h('dd', {}, v)])), h('p', {}, e.explanation),
    h('p', { class: 'muted' }, 'A repeat of the same alert is stored again only after 60 seconds or if it gets more severe. Every flagged reading still counts as an occurrence.'));
}

function renderIncident(incident) {
  $('work').hidden = !incident;
  if (!incident) { fill($('timeline')); return fill($('incident'), h('p', { class: 'muted' }, 'An incident opens when a reading crosses a limit.')); }
  const locked = past !== null, closed = !canComment(incident.status), next = allowedAction(incident.status);
  for (const b of $('actions').children) { b.disabled = locked || closed; b.classList.toggle('primary', b.dataset.action === next); }
  for (const id of ['actor', 'note', 'comment']) $(id).disabled = locked || closed;
  $('cite').disabled = locked || closed || !session.evidence;
  const metrics = new Set(incident.evidence.map(e => e.metric));
  const escalated = incident.activities.some(a => a.activity === 'SEVERITY_ESCALATED');
  fill($('incident'),
    h('ol', { class: 'steps', 'aria-label': 'Incident progress' }, STATES.map(s => h('li', { 'aria-current': s === incident.status && 'step' }, words(s)))),
    h('dl', {}, h('dt', {}, 'Incident'), h('dd', { id: 'incidentId' }, incident.id), h('dt', {}, 'Vehicle'), h('dd', {}, incident.vehicleId),
      h('dt', {}, 'Peak severity'), h('dd', {}, statusTag(incident.severity)),
      h('dt', {}, 'Occurrences'), h('dd', { id: 'occurrences' }, `${incident.occurrences} flagged ${incident.occurrences === 1 ? 'reading' : 'readings'}`),
      h('dt', {}, 'Evidence'), h('dd', {}, `${incident.evidence.length} stored`)),
    (metrics.size > 1 || escalated) && h('p', { class: 'why' }, `Still ${incident.id}: every warning or critical reading on a vehicle joins its active incident, whichever reading it is. Being grouped does not mean the problems share a cause.`));
  fill($('timeline'), h('h3', {}, 'Timeline'), h('ol', { class: 'timeline' }, incident.activities.map(a => h('li', {},
    `${time(a.second)} · ${a.actor} · ${words(a.activity)}${a.from ? ` (${words(a.from)} to ${words(a.to)})` : ''}`, a.comment && h('div', { class: 'muted' }, a.comment)))));
}

function renderWhatIf() {
  $('whatIfLocked').hidden = Boolean(comparison);
  $('whatIf').hidden = !comparison;
  if (!comparison) return;
  const { original, alternative } = comparison;
  const chosen = Number(document.querySelector('input[name=limit]:checked').value);
  const other = chosen === DEFAULT_WARNING_C ? ALTERNATIVE_WARNING_C : DEFAULT_WARNING_C;
  const picked = chosen === DEFAULT_WARNING_C ? original : alternative;
  const trial = new Run(run.fixture, chosen);
  trial.advanceTo(run.fixture.durationSeconds);
  const view = trial.viewAt();
  const v = view.vehicles.find(x => x.id === view.evidence[0]?.vehicleId) ?? view.vehicles[0];
  fill($('whatIfChart'), h('h3', {}, `${v.id} motor temperature (°C), flagged at ${chosen}°C`), temperatureChart($('whatIfChart'), {
    points: v.samples.map(s => ({ second: s.second, value: s.motorTemperatureC, severity: severityOf(view, s.id, 'motorTemperatureC') })),
    duration: run.fixture.durationSeconds, note: { second: picked.firstWarning, text: 'First warning' },
    label: `Motor temperature with the ${chosen}°C warning selected. The table below compares both settings.`,
    limits: [{ value: other, label: `Limit ${other}`, kind: 'warning', off: true }, { value: chosen, label: `Limit ${chosen}`, kind: 'warning' }, { value: run.limits.motorTemperatureC.critical, label: `Critical ${run.limits.motorTemperatureC.critical}`, kind: 'critical' }]
  }));
  $('takeaway').textContent = chosen === DEFAULT_WARNING_C ? 'This is the original setting. Choose 65°C to see what an earlier warning would change.' : comparison.takeaway;
  const at = s => s === null ? 'Not reached' : time(s);
  const rows = [
    ['First warning', r => at(r.firstWarning)], ['First critical temperature', r => at(r.firstCritical)],
    ['Warning time before critical', r => r.warningTime === null ? 'Not applicable' : `${r.warningTime} s`],
    ['Flagged readings', r => r.qualifyingEvaluations], ['Stored evidence', r => r.storedEvidence], ['Incidents opened', r => r.incidentsOpened]
  ];
  fill($('whatIfTable'), h('table', {}, h('thead', {}, h('tr', {}, ['Measure', 'Original 70°C', 'Alternative 65°C'].map(t => h('th', { scope: 'col' }, t)))),
    h('tbody', {}, rows.map(([name, value]) => h('tr', {}, h('th', { scope: 'row' }, name), h('td', {}, String(value(original))), h('td', {}, String(value(alternative))))))));
}

function renderReport() {
  const { incidents } = buildReport(run, comparison);
  $('download').hidden = incidents.length === 0;
  if (incidents.length === 0) return fill($('report'), h('p', { class: 'muted' }, 'The report appears once an incident has been opened.'));
  fill($('report'), h('p', {}, 'Simulated data. No real vehicle was monitored or repaired.'), incidents.map(i => [
    h('p', {}, `${i.id} on ${i.vehicle} is ${i.state.toLowerCase()}. It opened at ${time(i.openedSecond)}, peaked at ${i.peakSeverity.toLowerCase()} and was seen in ${i.occurrences} flagged ${i.occurrences === 1 ? 'reading' : 'readings'}.`),
    h('ul', {}, i.evidence.map(e => h('li', {}, `${time(e.second)}: ${METRICS[e.metric].label} ${reading(e.metric, e.value)}, limit ${reading(e.metric, e.limit)} (${e.id})`))),
    h('p', {}, i.resolutionNote ? `Resolution note: ${i.resolutionNote}` : 'No resolution note yet.')
  ]).flat(), comparison && h('p', {}, `Earlier warning at 65°C: ${comparison.takeaway}`));
}

// ---- operator work ----
function work(attempt) {
  if (past !== null) return;
  const incident = run.viewAt().incidents.at(-1);
  const { error } = attempt(incident.id, { actor: $('actor').value, note: $('note').value, second: player.second });
  $('workError').textContent = error ?? '';
  if (!error) $('note').value = '';
  render();
  if (error && $('note').value.trim() === '') $('note').focus();
}

$('actions').addEventListener('click', e => {
  const { action } = e.target.dataset;
  if (action) work((id, details) => run.act(id, action, details));
});
$('work').addEventListener('submit', e => { e.preventDefault(); work((id, details) => run.comment(id, details)); });
$('cite').addEventListener('click', () => {
  const note = $('note');
  note.value = `${note.value}${note.value && !note.value.endsWith(' ') ? ' ' : ''}${session.evidence} `;
  note.focus();
});

$('download').addEventListener('click', () => {
  const url = URL.createObjectURL(new Blob([JSON.stringify(buildReport(run, comparison), null, 2)], { type: 'application/json' }));
  h('a', { href: url, download: `fault-replay-${run.fixture.id}.json` }).click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
  session.savedNotes = noteCount();
});

// ---- playback ----
$('play').addEventListener('click', () => { if (player.playing) player.pause(); else { lastTick = performance.now(); player.play(); } render(); });
$('step').addEventListener('click', () => { player.step(); render(); });
$('speed').addEventListener('change', e => { player.speed = Number(e.target.value); });
$('scrub').addEventListener('input', e => {
  player.pause();
  const second = Number(e.target.value);
  past = second < lastSample() ? second : null;
  render();
});
$('latest').addEventListener('click', () => { past = null; render(); $('scrub').focus(); });
$('reset').addEventListener('click', () => discardThen(() => begin(run.fixture)));
$('scenario').addEventListener('change', e => discardThen(() => load(e.target.value), () => { e.target.value = run.fixture.id; }));
$('retry').addEventListener('click', () => load($('scenario').value));
document.querySelectorAll('input[name=limit]').forEach(r => r.addEventListener('change', renderWhatIf));
addEventListener('beforeunload', e => { if (hasUnsavedNotes()) e.preventDefault(); });
let resizing;
addEventListener('resize', () => { clearTimeout(resizing); resizing = setTimeout(() => { if (player) render(); }, 150); });

setInterval(() => {
  if (!player?.playing) return;
  const now = performance.now(), before = lastSample();
  player.tick(now - lastTick);
  lastTick = now;
  // Redraw everything only when a sample arrives; between samples just the clock moves.
  if (lastSample() !== before || player.ended) render(); else renderClock();
}, TICK_MS);

// Browsers may restore old form values on reload, so start from known ones.
$('scenario').value = 'motor-fault';
$('speed').value = '1';
load('motor-fault');
