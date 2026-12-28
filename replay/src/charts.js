import { h, time } from './dom.js';

const LEFT = 34, RIGHT = 12;

function frame(container, height, duration, label) {
  const width = Math.max(260, Math.floor(container.clientWidth));
  const x = second => LEFT + second / duration * (width - LEFT - RIGHT);
  const svg = h('svg', { class: 'chart', viewBox: `0 0 ${width} ${height}`, role: 'img', 'aria-label': label });
  for (const s of [0, duration / 2, duration])
    svg.append(h('text', { x: x(s), y: height - 4, 'text-anchor': s === 0 ? 'start' : s === duration ? 'end' : 'middle' }, time(Math.round(s))));
  return { svg, width, x };
}

/** Shows the nearest reading under the pointer. The table beside each chart gives the same values without a pointer. */
function addReadout(svg, points, x, top, bottom, describe) {
  const readout = h('p', { class: 'readout', 'aria-hidden': 'true' }, 'Point at the chart to read a value.');
  const cross = h('line', { class: 'cross', y1: top, y2: bottom, visibility: 'hidden' });
  svg.append(cross);
  svg.addEventListener('pointermove', e => {
    if (!points.length) return;
    const at = (e.clientX - svg.getBoundingClientRect().left) * svg.viewBox.baseVal.width / svg.clientWidth;
    const p = points.reduce((a, b) => Math.abs(x(b.second) - at) < Math.abs(x(a.second) - at) ? b : a);
    cross.setAttribute('x1', x(p.second)); cross.setAttribute('x2', x(p.second)); cross.setAttribute('visibility', 'visible');
    readout.textContent = `${time(p.second)}: ${describe(p)}`;
  });
  svg.addEventListener('pointerleave', () => cross.setAttribute('visibility', 'hidden'));
  return readout;
}

/** points: { second, value, severity }, limits: { value, label, kind, off }, note: { second, text } */
export function temperatureChart(container, { points, limits, duration, note, label }) {
  const height = 220, top = 14, bottom = height - 22;
  const known = points.filter(p => p.value !== null);
  const values = [...known.map(p => p.value), ...limits.map(l => l.value)];
  const low = Math.floor((Math.min(...values) - 3) / 10) * 10, high = Math.ceil((Math.max(...values) + 3) / 10) * 10;
  const { svg, width, x } = frame(container, height, duration, label);
  const y = value => bottom - (value - low) / (high - low) * (bottom - top);
  for (let v = low; v <= high; v += 10)
    svg.append(h('line', { class: 'axis', x1: LEFT, x2: width - RIGHT, y1: y(v), y2: y(v) }), h('text', { x: LEFT - 6, y: y(v) + 4, 'text-anchor': 'end' }, String(v)));
  for (const l of limits) svg.append(
    h('line', { class: `limit ${l.kind}${l.off ? ' off' : ''}`, x1: LEFT, x2: width - RIGHT, y1: y(l.value), y2: y(l.value) }),
    h('text', { class: 'label', x: width - RIGHT, y: y(l.value) - 4, 'text-anchor': 'end' }, l.label));
  // A missing reading breaks the line instead of being drawn as zero.
  let gap = true;
  const path = points.map(p => { if (p.value === null) { gap = true; return ''; } const c = `${gap ? 'M' : 'L'}${x(p.second)} ${y(p.value)}`; gap = false; return c; }).join('');
  if (path) svg.append(h('path', { class: 'line', d: path }));
  for (const p of known) svg.append(h('circle', { class: `point ${(p.severity ?? '').toLowerCase()}`, cx: x(p.second), cy: y(p.value), r: 5 }));
  const noted = note && known.find(p => p.second === note.second);
  if (noted) svg.append(
    h('line', { class: 'cross', x1: x(noted.second), x2: x(noted.second), y1: y(noted.value) + 6, y2: bottom }),
    h('text', { class: 'label', x: x(noted.second) + 6, y: bottom - 6 }, note.text));
  const describe = p => p.value === null ? 'no reading' : `${p.value}°C${p.severity ? `, ${p.severity.toLowerCase()}` : ''}`;
  return [svg, addReadout(svg, points, x, top, bottom, describe)];
}

export function stopsChart(container, { points, limit, duration, label }) {
  const height = 110, top = 14, bottom = height - 22;
  const high = Math.max(limit + 2, ...points.map(p => p.value ?? 0));
  const { svg, width, x } = frame(container, height, duration, label);
  const y = value => bottom - value / high * (bottom - top);
  svg.append(
    h('line', { class: 'axis', x1: LEFT, x2: width - RIGHT, y1: bottom, y2: bottom }),
    h('line', { class: 'limit warning', x1: LEFT, x2: width - RIGHT, y1: y(limit), y2: y(limit) }),
    h('text', { class: 'label', x: width - RIGHT, y: y(limit) - 4, 'text-anchor': 'end' }, `Warning ${limit}`));
  const bar = 10;
  for (const p of points) if (p.value) svg.append(
    h('rect', { class: 'bar', x: Math.min(x(p.second) - bar / 2, width - RIGHT - bar), y: y(p.value), width: bar, height: bottom - y(p.value), rx: 2 }),
    h('text', { class: 'label', x: x(p.second), y: y(p.value) - 4, 'text-anchor': 'middle' }, String(p.value)));
  return svg;
}
