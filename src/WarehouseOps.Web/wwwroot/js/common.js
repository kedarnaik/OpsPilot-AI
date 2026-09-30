// Shared helpers. All DOM writes use textContent (data is never injected as HTML).
const POLL_MS = 5000;

async function api(path, options) {
  const ctrl = new AbortController();
  const timer = setTimeout(() => ctrl.abort(), 4000);
  try {
    const res = await fetch(path, { ...options, signal: ctrl.signal });
    if (!res.ok) { const e = new Error('HTTP ' + res.status); e.status = res.status; throw e; }
    return res.status === 204 ? null : await res.json();
  } finally { clearTimeout(timer); }
}

let lastOk = null;
function setConnection(ok, detail) {
  const badge = document.getElementById('connBadge');
  const banner = document.getElementById('banner');
  badge.className = 'badge ' + (ok ? 'text-bg-success' : 'text-bg-danger');
  badge.textContent = ok ? 'connected' : 'DISCONNECTED';
  if (ok) { lastOk = new Date(); banner.classList.add('d-none'); }
  else {
    banner.classList.remove('d-none');
    banner.textContent = 'Cannot reach the server (' + detail + '). Values shown may be stale.' +
      (lastOk ? ' Last successful update: ' + lastOk.toLocaleTimeString() + '.' : '');
  }
}

function setMode(transport) {
  const b = document.getElementById('modeBadge');
  if (!transport) { b.textContent = 'mode: unknown'; b.className = 'badge text-bg-secondary me-2'; return; }
  b.textContent = transport.label + (transport.reachable ? '' : ' (unavailable)');
  b.className = 'badge me-2 ' + (transport.mode === 'DEMO' ? 'text-bg-warning' : (transport.reachable ? 'text-bg-success' : 'text-bg-danger'));
}

function fmtTime(iso) { return iso ? new Date(iso).toLocaleTimeString() : '–'; }
function statusClass(s) { return (s || '').toLowerCase(); }
function el(tag, cls, text) { const e = document.createElement(tag); if (cls) e.className = cls; if (text !== undefined) e.textContent = text; return e; }

function poll(fn) {
  const run = async () => { try { await fn(); setConnection(true); } catch (e) { setConnection(false, e.message || 'error'); } };
  run();
  return setInterval(run, POLL_MS);
}
