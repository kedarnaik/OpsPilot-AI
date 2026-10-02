// AI Assistant screen. The AI is optional: failures here never affect the other screens.
const SUGGESTIONS = [
  'Why is AMR-004 running slower than normal?',
  'Which equipment currently has warnings?',
  'What incidents remain unresolved?',
  'Show the latest telemetry for AMR-003.',
  'Summarise the most recent incidents.',
  'What should I investigate first for AMR-004?'
];
const q = document.getElementById('question');
const incidentSelect = document.getElementById('incidentSelect');
let lastEvidence = [];

function list(id, items, emptyText) {
  const ul = document.getElementById(id); ul.replaceChildren();
  if (!items.length) { ul.append(el('li', 'text-muted', emptyText)); return; }
  for (const t of items) ul.append(el('li', '', t));
}

function showUnavailable(text) {
  const b = document.getElementById('unavailable');
  b.textContent = text; b.classList.toggle('d-none', !text);
}

function renderAnswer(a) {
  showUnavailable('');
  lastEvidence = a.retrievedEvidence || [];
  document.getElementById('placeholder').classList.add('d-none');
  document.getElementById('result').classList.remove('d-none');
  const gen = document.getElementById('genBadge');
  gen.textContent = a.generatedBy === 'model' ? 'AI-generated (' + a.model + ')' : 'System reply (no AI used)';
  gen.className = 'badge ms-1 ' + (a.generatedBy === 'model' ? 'text-bg-info' : 'text-bg-secondary');

  document.getElementById('rSummary').textContent = a.summary;
  list('rObservations', a.observations, 'None stated.');
  list('rCauses', a.possibleCauses, 'None proposed.');
  list('rInvestigations', a.recommendedInvestigations, 'None suggested.');
  list('rLimitations', a.limitations, 'None stated.');

  const refs = document.getElementById('rRefs'); refs.replaceChildren();
  document.getElementById('refDetail').classList.add('d-none');
  if (!a.evidenceReferences.length) refs.append(el('span', 'text-muted small', 'No evidence references.'));
  for (const id of a.evidenceReferences) {
    const b = el('button', 'btn btn-sm btn-outline-info me-1 mb-1', id); b.type = 'button';
    b.addEventListener('click', () => {
      const e = lastEvidence.find(x => x.id === id);
      const d = document.getElementById('refDetail'); d.classList.remove('d-none'); d.replaceChildren();
      d.append(el('strong', '', id + ' (' + (e ? e.type : 'unknown') + '): '), el('span', '', e ? e.text : 'Record not found.'));
    });
    refs.append(b);
  }
  document.getElementById('rMeta').textContent = 'Retrieved ' + lastEvidence.length + ' records · answered in ' + (a.elapsedMs / 1000).toFixed(1) + ' s' +
    (a.equipmentId ? ' · equipment ' + a.equipmentId : '') + (a.incidentId ? ' · incident #' + a.incidentId : '');
}

// One message for every failure: what happened, why, and what still works. No duplicated prefixes.
function problemText(status, p) {
  const title = p.title || ('Request failed (HTTP ' + status + ')');
  const detail = p.detail ? ': ' + p.detail : '';
  const tail = (status === 503 || status === 504) ? ' Telemetry, anomalies and incidents keep working.' : '';
  return title + detail + tail;
}

const EXPECTED_MIN = '2 to 4 minutes', GIVE_UP_AFTER_S = 280;
let controller = null, timer = null;

function startWaiting() {
  const started = Date.now();
  const waiting = document.getElementById('waiting');
  const tick = () => {
    const s = Math.floor((Date.now() - started) / 1000);
    waiting.textContent = 'Waiting for the local model… ' + Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0') + ' elapsed. '
      + 'On this machine an answer usually takes ' + EXPECTED_MIN + ' and it gives up after about ' + Math.floor(GIVE_UP_AFTER_S / 60) + ':' + String(GIVE_UP_AFTER_S % 60).padStart(2, '0') + '. You can cancel.';
  };
  tick(); timer = setInterval(tick, 1000);
  waiting.classList.remove('d-none');
  document.getElementById('cancelBtn').classList.remove('d-none');
}

function stopWaiting() {
  clearInterval(timer); timer = null; controller = null;
  document.getElementById('waiting').classList.add('d-none');
  document.getElementById('cancelBtn').classList.add('d-none');
  document.getElementById('askBtn').disabled = false;
}

async function ask() {
  if (controller) return;   // one question at a time, also in the page
  const question = q.value.trim();
  if (!question) { showUnavailable('Type a question first.'); return; }
  document.getElementById('askBtn').disabled = true;
  showUnavailable('');
  controller = new AbortController();
  startWaiting();
  try {
    const res = await fetch('/api/copilot/ask', { method: 'POST', headers: { 'Content-Type': 'application/json' }, signal: controller.signal,
      body: JSON.stringify({ question, incidentId: incidentSelect.value ? Number(incidentSelect.value) : null }) });
    if (res.ok) { renderAnswer(await res.json()); loadHistory(); }
    else {
      let p = {}; try { p = await res.json(); } catch { /* ignore */ }
      showUnavailable(problemText(res.status, p));
      document.getElementById('result').classList.add('d-none');
      document.getElementById('placeholder').classList.remove('d-none');
    }
  } catch (e) {
    if (e.name === 'AbortError') showUnavailable('Cancelled. The model was told to stop; you can ask again.');
    else showUnavailable('Cannot reach the server (' + e.message + ').');
  } finally {
    stopWaiting();
  }
}

document.getElementById('cancelBtn').addEventListener('click', () => { if (controller) controller.abort(); });

async function loadStatus() {
  const badge = document.getElementById('aiStatus');
  try {
    const s = await api('/api/copilot/status');
    if (s.serviceReachable && s.ollamaReachable && s.modelAvailable) { badge.textContent = 'AI ready (' + s.model + ')'; badge.className = 'badge text-bg-success ms-1'; }
    else { badge.textContent = 'AI service unavailable'; badge.className = 'badge text-bg-danger ms-1'; }
  } catch { badge.textContent = 'AI service unavailable'; badge.className = 'badge text-bg-danger ms-1'; }
}

async function loadIncidents() {
  const data = await api('/api/incidents?status=ALL&limit=50');
  for (const i of data.items) { const o = el('option', '', '#' + i.id + ' ' + i.equipmentId + ' ' + i.status + ' – ' + i.title); o.value = i.id; incidentSelect.append(o); }
  const wanted = new URLSearchParams(location.search).get('incidentId');
  if (wanted && data.items.some(i => String(i.id) === wanted)) {
    incidentSelect.value = wanted;
    const inc = data.items.find(i => String(i.id) === wanted);
    if (!q.value) q.value = 'Why is ' + inc.equipmentId + ' running slower than normal?';
  }
}

async function loadHistory() {
  try {
    const data = await api('/api/copilot/sessions?limit=5' + (incidentSelect.value ? '&incidentId=' + incidentSelect.value : ''));
    const ul = document.getElementById('history'); ul.replaceChildren();
    if (!data.items.length) { ul.append(el('li', 'text-muted', 'None yet.')); return; }
    for (const s of data.items) ul.append(el('li', 'mb-1', fmtTime(s.createdAtUtc) + '  ' + s.question + '  (' + (s.elapsedMs / 1000).toFixed(1) + ' s)'));
  } catch { /* history is optional */ }
}

const sug = document.getElementById('suggestions');
for (const s of SUGGESTIONS) { const b = el('button', 'btn btn-sm btn-outline-secondary text-start', s); b.type = 'button'; b.addEventListener('click', () => { q.value = s; q.focus(); }); sug.append(b); }
document.getElementById('askBtn').addEventListener('click', ask);
q.addEventListener('keydown', e => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) ask(); });
incidentSelect.addEventListener('change', loadHistory);

(async () => {
  try { await loadIncidents(); } catch (e) { setConnection(false, e.message); }
  await loadStatus(); await loadHistory();
  poll(async () => { const s = await api('/api/dashboard/summary'); setMode(s.transport); });
  setInterval(loadStatus, 15000);
})();
