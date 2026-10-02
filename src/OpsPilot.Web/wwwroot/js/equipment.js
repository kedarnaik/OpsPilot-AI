// Equipment & telemetry screen: latest readings + history charts, polled every 5 s.
const METRICS = [
  { key: 'motorTemperatureC', label: 'Motor temperature', canvas: 'chartTemp', color: '#f59e0b' },
  { key: 'batteryPercent', label: 'Battery', canvas: 'chartBattery', color: '#22c55e' },
  { key: 'taskDurationSeconds', label: 'Task duration', canvas: 'chartDuration', color: '#3b82f6' },
  { key: 'vibrationIndex', label: 'Vibration index', canvas: 'chartVibration', color: '#a78bfa' }
];
const READOUTS = [
  ['motorTemperatureC', 'Motor temp (°C)'], ['batteryPercent', 'Battery (%)'], ['vibrationIndex', 'Vibration (index)'],
  ['taskDurationSeconds', 'Task duration (s)'], ['stopRetryCount', 'Stop/retry count']
];
const charts = {};
let scenariosEnabled = false;
const select = document.getElementById('equipSelect');

function chartFor(m) {
  if (charts[m.key]) return charts[m.key];
  charts[m.key] = new Chart(document.getElementById(m.canvas), {
    type: 'line',
    data: { labels: [], datasets: [{ label: m.label, data: [], borderColor: m.color, backgroundColor: m.color, pointRadius: 0, borderWidth: 2, tension: 0.2 }] },
    options: {
      animation: false, responsive: true, plugins: { legend: { display: false } },
      scales: { x: { ticks: { color: '#8fa3c0', maxTicksLimit: 8 }, grid: { color: '#1f3050' } }, y: { ticks: { color: '#8fa3c0' }, grid: { color: '#1f3050' } } }
    }
  });
  return charts[m.key];
}

function setBadge(id, text, cls) { const b = document.getElementById(id); b.textContent = text; b.className = 'badge ' + cls; }

async function refreshAnomalies(id) {
  const [sum, list] = await Promise.all([api('/api/dashboard/summary'), api('/api/anomalies?minutes=60&limit=20&equipmentId=' + encodeURIComponent(id))]);
  const v = sum.vehicles.find(x => x.equipmentId === id);
  const st = v ? v.anomalyStatus : 'Unavailable';
  setBadge('anomalyBadge', st === 'None' ? 'None' : st, { None: 'text-bg-success', WARNING: 'text-bg-warning', CRITICAL: 'text-bg-danger' }[st] || 'text-bg-secondary');
  const body = document.querySelector('#anomTable tbody'); body.replaceChildren();
  document.getElementById('anomEmpty').classList.toggle('d-none', list.items.length > 0);
  for (const a of list.items) {
    const tr = el('tr');
    tr.append(el('td', '', fmtTime(a.detectedAtUtc)), el('td', a.severity === 'CRITICAL' ? 'st-fault' : 'st-warning', a.severity), el('td', '', a.metric),
      el('td', '', a.method), el('td', '', String(a.observedValue)), el('td', '', a.baselineOrThreshold === null ? '–' : String(a.baselineOrThreshold)),
      el('td', 'small', a.explanation), el('td', 'small', a.telemetryEventId ? 'telemetry #' + a.telemetryEventId : '–'));
    body.append(tr);
  }
}

async function refresh() {
  const id = select.value;
  if (!id) return;
  const minutes = document.getElementById('rangeSelect').value;
  const [latest, hist] = await Promise.all([
    api('/api/equipment/' + encodeURIComponent(id) + '/telemetry/latest'),
    api('/api/equipment/' + encodeURIComponent(id) + '/telemetry?minutes=' + minutes)
  ]);

  if (scenariosEnabled && document.activeElement !== document.getElementById('scenarioSelect')) {
    const cur = (await api('/api/demo/scenarios')).current[id];
    document.getElementById('scenarioSelect').value = cur || 'Normal';
  }

  await refreshAnomalies(id);

  const stCls = { normal: 'text-bg-success', warning: 'text-bg-warning', fault: 'text-bg-danger' }[statusClass(latest.operationalStatus)] || 'text-bg-secondary';
  setBadge('statusBadge', latest.operationalStatus, stCls);
  setBadge('sourceBadge', latest.source.label, latest.source.isLive ? 'text-bg-success' : 'text-bg-warning');
  document.getElementById('lastUpdated').textContent = latest.lastUpdatedUtc ? fmtTime(latest.lastUpdatedUtc) + ' (' + latest.ageSeconds + ' s ago)' : 'never';
  document.getElementById('staleBadge').classList.toggle('d-none', !latest.isStale);
  document.getElementById('noData').classList.toggle('d-none', !!latest.lastUpdatedUtc);

  const box = document.getElementById('latest'); box.replaceChildren();
  for (const [key, label] of READOUTS) {
    const m = latest.metrics[key];
    const col = el('div', 'col-6 col-md-4 col-xl'); const r = el('div', 'readout');
    r.append(el('div', 'l', label), el('div', 'v', m ? String(m.value) : 'Unavailable'));
    col.append(r); box.append(col);
  }

  for (const m of METRICS) {
    const pts = hist.series[m.key] || [];
    const c = chartFor(m);
    c.data.labels = pts.map(p => fmtTime(p.t));
    c.data.datasets[0].data = pts.map(p => p.v);
    c.update('none');
  }
}

async function loadEquipment() {
  const list = await api('/api/equipment');
  const wanted = new URLSearchParams(location.search).get('id') || sessionStorage.getItem('selectedEquipment');
  for (const e of list) { const o = el('option', '', e.externalReference + ' – ' + e.name); o.value = e.externalReference; select.append(o); }
  if (wanted && list.some(e => e.externalReference === wanted)) select.value = wanted;
  select.addEventListener('change', () => { sessionStorage.setItem('selectedEquipment', select.value); refresh().catch(e => setConnection(false, e.message)); });
  document.getElementById('rangeSelect').addEventListener('change', () => refresh().catch(e => setConnection(false, e.message)));
}

async function initScenarios() {
  try { await api('/api/demo/scenarios'); } catch { return; } // routes disabled outside the demo environment
  scenariosEnabled = true;
  document.getElementById('scenarioBox').classList.remove('d-none');
  document.getElementById('scenarioApply').addEventListener('click', async () => {
    const s = document.getElementById('scenarioSelect').value;
    try { await api('/api/demo/scenarios/' + s + '/run?equipmentId=' + encodeURIComponent(select.value), { method: 'POST' }); await refresh(); }
    catch (e) { setConnection(false, e.message); }
  });
}

(async () => {
  try { await loadEquipment(); await initScenarios(); } catch (e) { setConnection(false, e.message); }
  poll(refresh);
  poll(async () => { const s = await api('/api/dashboard/summary'); setMode(s.transport); });
})();
