// Lists every text the simulator shows and checks that ar.json has an Arabic line for each.
//
//   npm run i18n:check          report missing / unused Arabic texts
//   npm run i18n:check -- --write   also rewrite en.json with the full, sorted list of texts
//
// Texts are found in: {{ 'Text' | t }} in templates, t('Text') in code, the menu titles, and the
// fixed labels in src/app/core/models (device states, door modes, punch states, ...).
import { readFileSync, writeFileSync, readdirSync, statSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const app = join(root, 'src', 'app');
const i18n = join(root, 'src', 'assets', 'i18n');

function walk(dir, out = []) {
  for (const name of readdirSync(dir)) {
    const p = join(dir, name);
    if (statSync(p).isDirectory()) {
      if (name !== 'demo') walk(p, out);
    } else if (/\.(ts|html)$/.test(name) && !name.endsWith('.spec.ts')) out.push(p);
  }
  return out;
}

const unescape = (s) => s.replace(/\\'/g, "'").replace(/\\"/g, '"').replace(/\\\\/g, '\\');
const keys = new Set();
const add = (s) => {
  const k = unescape(s).replace(/\s+/g, ' ').trim();
  if (k && /[A-Za-z]/.test(k)) keys.add(k);
};

for (const file of walk(app)) {
  const src = readFileSync(file, 'utf8');
  for (const m of src.matchAll(/'((?:[^'\\]|\\.)*)'\s*\)?\s*\|\s*t\b/g)) add(m[1]);
  for (const m of src.matchAll(/\(\s*'((?:[^'\\]|\\.)*)'\s*\?\s*'((?:[^'\\]|\\.)*)'\s*:\s*'((?:[^'\\]|\\.)*)'\s*\)\s*\|\s*t\b/g)) add(m[3]);
  for (const m of src.matchAll(/\?\s*'((?:[^'\\]|\\.)*)'\s*:\s*'((?:[^'\\]|\\.)*)'\s*\)\s*\|\s*t\b/g)) { add(m[1]); add(m[2]); }
  // ( a ? 'Text' : b ) | t – every quoted text in the brackets except values compared with === / !==
  for (const m of src.matchAll(/\(([^()]*(?:\([^()]*\)[^()]*)*)\)\s*\|\s*t\b/g))
    for (const v of m[1].matchAll(/(===|!==)?\s*'((?:[^'\\]|\\.)*)'/g)) if (!v[1]) add(v[2]);
  if (file.endsWith('.html')) for (const m of src.matchAll(/\blabel:\s*'((?:[^'\\]|\\.)*)'/g)) add(m[1]);
  if (file.endsWith('.ts')) {
    for (const m of src.matchAll(/\b(?:t|translate)\(\s*'((?:[^'\\]|\\.)*)'/g)) add(m[1]);
    for (const m of src.matchAll(/\b(?:t|translate)\(\s*([a-z]+)\s*>\s*1\s*\?\s*'((?:[^'\\]|\\.)*)'\s*:\s*'((?:[^'\\]|\\.)*)'/g)) { add(m[2]); add(m[3]); }
  }
  const isModel = file.includes(join('core', 'models')) || /navigation\.ts$|dashboard\.ts$|device-terminal\.ts$|scenarios\.ts$|verification\.ts$/.test(file);
  if (isModel) {
    for (const m of src.matchAll(/export type \w+\s*=([^;]+);/g)) for (const v of m[1].matchAll(/'([^']+)'/g)) add(v[1]);
    for (const m of src.matchAll(/\b(?:label|title|detail|short|description|text)\s*:\s*'((?:[^'\\]|\\.)*)'/g)) add(m[1]);
    for (const m of src.matchAll(/'[a-z-]+'\s*:\s*'((?:[^'\\]|\\.)*)'/g)) add(m[1]);
    for (const m of src.matchAll(/^\s+(?:In|Out|InOut)\s*:\s*'([^']+)'/gm)) add(m[1]);
  }
  if (/scenarios\.ts$/.test(file)) for (const m of src.matchAll(/^\s+[a-z]+\s*:\s*'([A-Z][^']+)'/gm)) add(m[1]);
  if (/scenario\.ts$/.test(file)) for (const m of src.matchAll(/name\s*:\s*'((?:[^'\\]|\\.)*)'/g)) add(m[1]);
  if (/access\.ts$/.test(file)) for (const m of src.matchAll(/WEEKDAYS = \[([^\]]+)\]/g)) for (const v of m[1].matchAll(/'([^']+)'/g)) add(v[1]);
}

// Technical words that stay as they are.
for (const k of ['ATTLOG', 'ATTPHOTO', 'OPERLOG', 'RTLOG', 'mock', 'http', 'full-day', 'morning-rush', 'late-arrivals', 'missed-punches', 'night-shift', 'duplicates', 'failures', 'load', '%', 'bg-danger', 'bufferUsed', 'createdAt', 'id', 'lastHeartbeatAt', 'network', 'rebootUntil', 'status', 'updatedAt', 'users', 'InOut']) keys.delete(k);

const read = (name) => {
  try {
    return JSON.parse(readFileSync(join(i18n, name), 'utf8'));
  } catch {
    return {};
  }
};
const ar = read('ar.json');
const sorted = [...keys].sort((a, b) => a.localeCompare(b));
const missing = sorted.filter((k) => !ar[k]);
const unused = Object.keys(ar).filter((k) => !keys.has(k) && !k.startsWith('_'));

if (process.argv.includes('--write')) {
  const en = read('en.json');
  const out = { _about: en._about ?? 'English texts. Change the right-hand side to reword a text; the left-hand side is the key used in the code.' };
  for (const k of sorted) out[k] = en[k] ?? k;
  writeFileSync(join(i18n, 'en.json'), JSON.stringify(out, null, 2) + '\n');
  console.log(`en.json: ${sorted.length} texts`);
}
if (process.argv.includes('--missing')) writeFileSync(join(root, 'i18n-missing.json'), JSON.stringify(Object.fromEntries(missing.map((k) => [k, ''])), null, 2));

console.log(`${sorted.length} texts, ${missing.length} missing in ar.json, ${unused.length} in ar.json not used any more.`);
for (const k of missing) console.log('  missing: ' + k);
for (const k of unused) console.log('  unused:  ' + k);
process.exit(missing.length ? 1 : 0);
