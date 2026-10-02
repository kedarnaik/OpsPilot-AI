// Operations Overview: polls /api/dashboard/summary every 5 s.
const SVGNS = 'http://www.w3.org/2000/svg';
const AREAS = {
  'receiving': [20, 30], 'storage-a': [220, 30], 'storage-b': [420, 30], 'picking': [620, 30],
  'charging': [20, 220], 'packing': [420, 220], 'dispatch': [620, 220]
};
const AREA_W = 160, AREA_H = 150;
const STATUS_COLOR = { normal: '#22c55e', warning: '#f59e0b', fault: '#ef4444', offline: '#ef4444' };
let selected = sessionStorage.getItem('selectedEquipment');
let lastSummary = null;

function unavailable(id, text) { const e = document.getElementById(id); e.textContent = text; e.classList.add('unavail'); }
function value(id, v) {
  const e = document.getElementById(id);
  if (v === null || v === undefined) { e.textContent = 'Unavailable'; e.classList.add('unavail'); }
  else { e.textContent = v; e.classList.remove('unavail'); }
}

function select(id) { selected = id; sessionStorage.setItem('selectedEquipment', id); if (lastSummary) render(lastSummary); }

function renderMap(s) {
  const map = document.getElementById('map');
  map.replaceChildren();
  const known = new Set(s.locations.map(l => l.id));
  const names = Object.fromEntries(s.locations.map(l => [l.id, l.name]));
  for (const [id, [x, y]] of Object.entries(AREAS)) {
    if (!known.has(id)) continue;
    const r = document.createElementNS(SVGNS, 'rect');
    r.setAttribute('class', 'area'); r.setAttribute('x', x); r.setAttribute('y', y);
    r.setAttribute('width', AREA_W); r.setAttribute('height', AREA_H); r.setAttribute('rx', 8);
    const t = document.createElementNS(SVGNS, 'text');
    t.setAttribute('class', 'area-label'); t.setAttribute('x', x + 10); t.setAttribute('y', y + 22);
    t.textContent = names[id];
    map.append(r, t);
  }
  const perArea = {};
  const unplaced = [];
  for (const v of s.vehicles) {
    if (!v.position || !AREAS[v.position]) { unplaced.push(v); continue; }
    const n = perArea[v.position] = (perArea[v.position] || 0);
    perArea[v.position]++;
    const [ax, ay] = AREAS[v.position];
    const cx = ax + 40 + (n % 3) * 40, cy = ay + 70 + Math.floor(n / 3) * 40;
    const g = document.createElementNS(SVGNS, 'g');
    g.setAttribute('class', 'veh' + (v.equipmentId === selected ? ' selected' : '') + (v.isStale ? ' stale' : ''));
    const c = document.createElementNS(SVGNS, 'circle');
    c.setAttribute('cx', cx); c.setAttribute('cy', cy); c.setAttribute('r', 16);
    c.setAttribute('fill', v.isStale ? '#64748b' : (STATUS_COLOR[statusClass(v.operationalStatus)] || '#64748b'));
    const label = document.createElementNS(SVGNS, 'text');
    label.setAttribute('x', cx); label.setAttribute('y', cy + 4); label.textContent = v.equipmentId.replace('AMR-', '#');
    const title = document.createElementNS(SVGNS, 'title');
    title.textContent = v.equipmentId + ' · ' + v.operationalStatus + ' · ' + (v.vehicleState || 'state n/a');
    g.append(c, label, title);
    g.addEventListener('click', () => select(v.equipmentId));
    map.append(g);
  }
  const label = document.getElementById('mapLabel');
  label.textContent = s.transport.mode === 'DEMO' ? 'DEMO schematic' : '';
  label.className = s.transport.mode === 'DEMO' ? 'badge text-bg-warning ms-2' : 'd-none';
  const un = document.getElementById('unplaced');
  if (s.locations.length === 0) un.textContent = 'No schematic layout is available for this transport source; vehicles are listed in the table below.';
  else un.textContent = unplaced.length ? 'Position unknown: ' + unplaced.map(v => v.equipmentId).join(', ') : '';
}

function anomalyCell(v) {
  const td = el('td');
  if (v.anomalyStatus === 'Unavailable') { td.append(el('span', 'badge text-bg-secondary', 'Unavailable')); return td; }
  if (v.anomalyStatus === 'None') { td.append(el('span', 'badge text-bg-success', 'None')); return td; }
  const b = el('span', 'badge ' + (v.anomalyStatus === 'CRITICAL' ? 'text-bg-danger' : 'text-bg-warning'), v.anomalyStatus + ' x' + v.activeAnomalies.length);
  b.title = v.activeAnomalies.map(a => a.metric + ' (' + a.method + ')').join(', ');
  td.append(b);
  return td;
}

function incidentCell(v) {
  const td = el('td');
  if (v.openIncidentId) { const a = el('a', 'badge text-bg-danger text-decoration-none', '#' + v.openIncidentId); a.href = '/Incidents?id=' + v.openIncidentId; a.addEventListener('click', e => e.stopPropagation()); td.append(a); }
  else td.append(el('span', 'text-muted', '–'));
  return td;
}

function renderTable(s) {
  const body = document.querySelector('#equipTable tbody');
  body.replaceChildren();
  for (const v of s.vehicles) {
    const tr = el('tr', v.equipmentId === selected ? 'selrow' : '');
    const st = el('td'); st.append(el('span', 'dot ' + statusClass(v.operationalStatus)), el('span', 'st-' + statusClass(v.operationalStatus), v.operationalStatus));
    const tel = el('td', '', v.lastTelemetryUtc ? fmtTime(v.lastTelemetryUtc) : 'No data');
    if (v.isStale) tel.append(' ', el('span', 'badge text-bg-danger', 'STALE'));
    tr.append(el('td', '', v.equipmentId), el('td', '', v.name), st, tel,
      anomalyCell(v), incidentCell(v), el('td', '', v.assignedOrder || '–'), el('td', 'small', v.telemetrySourceLabel));
    tr.addEventListener('click', () => select(v.equipmentId));
    body.append(tr);
  }
}

function renderSelected(s) {
  const box = document.getElementById('selected');
  const v = s.vehicles.find(x => x.equipmentId === selected);
  box.replaceChildren();
  if (!v) { box.textContent = 'Click a vehicle on the map or a row in the table.'; box.className = 'small text-muted'; return; }
  box.className = 'small';
  const rows = [
    ['Equipment', v.equipmentId + ' – ' + v.name], ['Status', v.operationalStatus + (v.isStale ? ' (telemetry STALE)' : '')],
    ['Telemetry source', v.telemetrySourceLabel], ['Last telemetry', v.lastTelemetryUtc ? fmtTime(v.lastTelemetryUtc) + ' (' + v.ageSeconds + ' s ago)' : 'None received'],
    ['Anomaly status', v.anomalyStatus + (v.activeAnomalies.length ? ': ' + v.activeAnomalies.map(a => a.metric).join(', ') : '')], ['Simulation scenario', v.scenario], ['Position (' + (v.transportSource || 'transport') + ')', v.position || 'Unknown'],
    ['Vehicle state', v.vehicleState || 'Unavailable'], ['Open incident', v.openIncidentId ? '#' + v.openIncidentId : 'None'], ['Assigned task', v.assignedOrder || 'None']
  ];
  const dl = el('dl', 'row mb-2');
  for (const [k, val] of rows) { dl.append(el('dt', 'col-5 text-muted fw-normal', k), el('dd', 'col-7', val)); }
  const link = el('a', 'btn btn-sm btn-outline-info', 'Open telemetry charts'); link.href = '/Equipment?id=' + encodeURIComponent(v.equipmentId);
  box.append(dl, link);
}

function renderTasks(s) {
  const src = document.getElementById('taskSource');
  src.textContent = s.transport.label; src.className = 'badge ms-1 ' + (s.transport.mode === 'DEMO' ? 'text-bg-warning' : 'text-bg-success');
  const counts = document.getElementById('taskCounts'); counts.replaceChildren();
  const body = document.querySelector('#orderTable tbody'); body.replaceChildren();
  if (!s.transportTasks) { counts.textContent = 'Not connected'; return; }
  for (const [k, n] of [['Pending', s.transportTasks.pending], ['Active', s.transportTasks.active], ['Completed', s.transportTasks.completed], ['Failed', s.transportTasks.failed]])
    counts.append(el('span', 'badge text-bg-secondary', k + ': ' + n));
  for (const o of s.orders) {
    const tr = el('tr');
    tr.append(el('td', '', o.orderId), el('td', '', o.vehicle || '–'), el('td', '', o.state));
    body.append(tr);
  }
}

function render(s) {
  lastSummary = s;
  setMode(s.transport);
  document.getElementById('notes').textContent = s.notes.join(' ');
  value('kpi-total', s.kpis.totalEquipment); value('kpi-active', s.kpis.activeEquipment);
  value('kpi-orders', s.kpis.activeTransportOrders); value('kpi-completed', s.kpis.completedOrders);
  value('kpi-incidents', s.kpis.activeIncidents); value('kpi-anomalies', s.kpis.anomalies);
  document.getElementById('updated').textContent = 'Updated ' + fmtTime(s.generatedAtUtc);
  renderMap(s); renderTable(s); renderSelected(s); renderTasks(s);
}

function renderFeed(items) {
  const box = document.getElementById('feed'); box.replaceChildren();
  if (items.length === 0) { box.append(el('span', 'text-muted', 'No incident activity yet.')); return; }
  for (const a of items) {
    const row = el('div', 'mb-1');
    row.append(el('span', 'text-muted', fmtTime(a.timestampUtc) + '  '), el('strong', '', a.equipmentId + ' '), el('span', '', a.actionType.replaceAll('_', ' ').toLowerCase() + ' by ' + a.actor + ' '));
    const link = el('a', '', '#' + a.incidentId); link.href = '/Incidents?id=' + a.incidentId; row.append(link);
    box.append(row);
  }
}

poll(async () => {
  const [summary, feed] = await Promise.all([api('/api/dashboard/summary'), api('/api/incidents/activity?limit=8')]);
  render(summary); renderFeed(feed.items);
});
