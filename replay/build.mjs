// Copies only the files a visitor needs into <output>/OpsPilot-AI. Usage: node build.mjs [output folder]
import { cpSync, existsSync, mkdirSync, readdirSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';

const FILES = [
  'index.html', 'style.css',
  ...['app', 'charts', 'compare', 'dom', 'fixture', 'player', 'report', 'rules', 'simulation', 'workflow'].map(n => `src/${n}.js`),
  'fixtures/motor-fault.json', 'fixtures/alert-storm.json'
];
const root = import.meta.dirname;
const output = resolve(process.argv[2] ?? join(root, '.preview'));
const allowed = new Set(FILES.map(f => join('OpsPilot-AI', f)));

// The whole output folder gets served, so refuse to share it with anything else.
const found = existsSync(output) ? readdirSync(output, { recursive: true, withFileTypes: true }).filter(e => !e.isDirectory()) : [];
const extra = found.map(e => relative(output, join(e.parentPath, e.name))).filter(f => !allowed.has(f));
if (extra.length) { console.error(`Not built. ${output} contains other files:\n${extra.join('\n')}`); process.exit(1); }

for (const file of FILES) {
  const target = join(output, 'OpsPilot-AI', file);
  mkdirSync(dirname(target), { recursive: true });
  cpSync(join(root, file), target);
}
console.log(`${FILES.length} files copied to ${join(output, 'OpsPilot-AI')}`);
