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

async function ask() {
  const question = q.value.trim();
  if (!question) { showUnavailable('Type a question first.'); return; }
  const btn = document.getElementById('askBtn'); btn.disabled = true;
  document.getElementById('waiting').classList.remove('d-none');
  try {
    const res = await fetch('/api/copilot/ask', { method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ question, incidentId: incidentSelect.value ? Number(incidentSelect.value) : null }) });
    if (res.ok) { renderAnswer(await res.json()); loadHistory(); }
    else {
      let p = {}; try { p = await res.json(); } catch { /* ignore */ }
      if (res.status === 503) showUnavailable('AI service unavailable. ' + (p.detail || '') + ' Telemetry, anomalies and incidents keep working.');
      else showUnavailable((p.title || 'Request failed') + (p.detail ? ': ' + p.detail : '') + ' (HTTP ' + res.status + ')');
      document.getElementById('result').classList.add('d-none');
      document.getElementById('placeholder').classList.remove('d-none');
    }
  } catch (e) {
    showUnavailable('Cannot reach the server (' + e.message + ').');
  } finally {
    btn.disabled = false; document.getElementById('waiting').classList.add('d-none');
  }
}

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
