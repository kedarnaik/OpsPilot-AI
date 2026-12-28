// All text goes through text nodes, so notes and data are never parsed as HTML.
const SVG = new Set(['svg', 'g', 'rect', 'circle', 'path', 'line', 'text', 'title']);

export function h(tag, props = {}, ...children) {
  const node = SVG.has(tag) ? document.createElementNS('http://www.w3.org/2000/svg', tag) : document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (value === null || value === undefined || value === false) continue;
    if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
    else node.setAttribute(key, value === true ? '' : value);
  }
  node.append(...children.flat().filter(c => c !== null && c !== undefined && c !== false));
  return node;
}

/** Swaps the content but keeps keyboard focus on the control with the same data-key, and open details open. */
export function fill(container, ...children) {
  const key = container.contains(document.activeElement) ? document.activeElement.dataset.key : null;
  const open = container.querySelector('details')?.open;
  container.replaceChildren(...children.flat().filter(Boolean));
  if (open) container.querySelector('details')?.setAttribute('open', '');
  if (key) container.querySelector(`[data-key="${key}"]`)?.focus({ preventScroll: true });
}

export const time = second => `${String(Math.floor(second / 60)).padStart(2, '0')}:${String(second % 60).padStart(2, '0')}`;
