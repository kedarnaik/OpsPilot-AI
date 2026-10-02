// Incidents screen: list + detail, polled every 5 s. The action form is static HTML so polling never wipes typed input.
const filter = document.getElementById('incFilter');
let selectedId = Number(new URLSearchParams(location.search).get('id')) || Number(sessionStorage.getItem('selectedIncident')) || null;

const SEV = { CRITICAL: 'text-bg-danger', WARNING: 'text-bg-warning' };
const STATUS = { OPEN: 'text-bg-danger', ACKNOWLEDGED: 'text-bg-warning', INVESTIGATING: 'text-bg-info', RESOLVED: 'text-bg-success', CLOSED: 'text-bg-secondary' };

function show(idx) { selectedId = idx; sessionStorage.setItem('selectedIncident', String(idx)); refresh().catch(e => setConnection(false, e.message)); }

function renderList(data) {
  document.getElementById('incTotal').textContent = '(' + data.total + ')';
  const body = document.querySelector('#incTable tbody'); body.replaceChildren();
  document.getElementById('incEmpty').classList.toggle('d-none', data.items.length > 0);
  for (const i of data.items) {
    const tr = el('tr', i.id === selectedId ? 'selrow' : '');
    tr.append(td(badge(i.severity, SEV[i.severity])), td(badge(i.status, STATUS[i.status])), el('td', '', i.equipmentId),
      el('td', 'small', fmtDateTime(i.createdAtUtc)), el('td', 'small', i.title + (i.occurrenceCount > 1 ? '  (seen ' + i.occurrenceCount + 'x)' : '')));
    const b = el('button', 'btn btn-sm btn-outline-info', 'View'); b.type = 'button'; b.addEventListener('click', ev => { ev.stopPropagation(); show(i.id); });
    tr.append(td(b));
    tr.addEventListener('click', () => show(i.id));
    body.append(tr);
  }
}

function td(child) { const c = el('td'); c.append(child); return c; }
function badge(text, cls) { return el('span', 'badge ' + (cls || 'text-bg-secondary'), text); }
function fmtDateTime(iso) { return iso ? new Date(iso).toLocaleString() : '–'; }

function renderDetail(d) {
  document.getElementById('detailEmpty').classList.add('d-none');
  document.getElementById('detail').classList.remove('d-none');
  const i = d.incident;
  document.getElementById('dTitle').textContent = '#' + i.id + '  ' + i.title;
  document.getElementById('askAi').href = '/Assistant?incidentId=' + i.id;
  const sev = document.getElementById('dSeverity'); sev.textContent = i.severity; sev.className = 'badge ' + (SEV[i.severity] || 'text-bg-secondary');
  const st = document.getElementById('dStatus'); st.textContent = i.status; st.className = 'badge ' + (STATUS[i.status] || 'text-bg-secondary');
  document.getElementById('dMeta').textContent = i.equipmentId + ' · opened ' + fmtDateTime(i.createdAtUtc) + ' · updated ' + fmtDateTime(i.updatedAtUtc) +
    (i.acknowledgedBy ? ' · acknowledged by ' + i.acknowledgedBy : '') + ' · seen ' + i.occurrenceCount + 'x';
  document.getElementById('dDescription').textContent = d.description;
  const res = document.getElementById('dResolution');
  res.classList.toggle('d-none', !d.resolutionNotes);
  res.textContent = d.resolutionNotes ? 'Resolution notes: ' + d.resolutionNotes : '';

  for (const btn of document.querySelectorAll('[data-action]')) {
    const a = btn.dataset.action;
    btn.disabled = a === 'comments' ? !d.canComment : !i.allowedActions.includes(a);
  }

  const tl = document.getElementById('timeline'); tl.replaceChildren();
  for (const a of d.activities) {
    const li = el('li', 'mb-1');
    const move = a.fromStatus || a.toStatus ? ' (' + (a.fromStatus || '–') + ' → ' + (a.toStatus || '–') + ')' : '';
    li.append(el('span', 'text-muted', fmtDateTime(a.timestampUtc) + '  '), el('strong', '', a.actionType + move), el('span', '', '  by ' + a.actor));
    if (a.comment) li.append(el('div', 'ms-3 text-muted', a.comment));
    tl.append(li);
  }

  const body = document.querySelector('#evTable tbody'); body.replaceChildren();
  for (const e of d.evidence) {
    const tr = el('tr');
    tr.append(el('td', '', fmtTime(e.detectedAtUtc)), el('td', e.severity === 'CRITICAL' ? 'st-fault' : 'st-warning', e.severity), el('td', '', e.metricName),
      el('td', '', e.detectionMethod), el('td', '', String(e.observedValue)), el('td', '', e.threshold === null ? '–' : String(e.threshold)),
      el('td', 'small', e.telemetryEventId ? 'telemetry #' + e.telemetryEventId : '–'));
    body.append(tr);
  }
}

async function refresh() {
  const list = await api('/api/incidents?limit=100&status=' + encodeURIComponent(filter.value));
  renderList(list);
  if (selectedId) {
    try { renderDetail(await api('/api/incidents/' + selectedId)); }
    catch (e) { if (e.status === 404) { selectedId = null; document.getElementById('detail').classList.add('d-none'); document.getElementById('detailEmpty').classList.remove('d-none'); } else throw e; }
  }
}

function message(text, ok) {
  const m = document.getElementById('actionMsg');
  m.textContent = text; m.className = 'small mt-2 ' + (ok ? 'text-success' : 'text-danger');
}

async function act(action) {
  if (!selectedId) return;
  const body = JSON.stringify({ actor: document.getElementById('actor').value, comment: document.getElementById('comment').value });
  try {
    const res = await fetch('/api/incidents/' + selectedId + '/' + action, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body });
    if (!res.ok) {
      let title = 'Request failed (HTTP ' + res.status + ')';
      try { const p = await res.json(); if (p.title) title = p.title; } catch { /* keep default */ }
      message(title, false);
      await refresh();
      return;
    }
    renderDetail(await res.json());
    document.getElementById('comment').value = '';
    message('Recorded: ' + action, true);
    renderList(await api('/api/incidents?limit=100&status=' + encodeURIComponent(filter.value)));
  } catch (e) { message('Could not reach the server: ' + e.message, false); }
}

for (const btn of document.querySelectorAll('[data-action]')) btn.addEventListener('click', () => act(btn.dataset.action));
filter.addEventListener('change', () => refresh().catch(e => setConnection(false, e.message)));
poll(async () => { await refresh(); const s = await api('/api/dashboard/summary'); setMode(s.transport); });
