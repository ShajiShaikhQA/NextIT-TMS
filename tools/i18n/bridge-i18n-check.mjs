// Lists every text NextIT Bridge shows and checks that ar.json has an Arabic line for each.
//
//   node tools/i18n/bridge-i18n-check.mjs            report missing / unused Arabic texts
//   node tools/i18n/bridge-i18n-check.mjs --write    also rewrite en.json with the full, sorted list
//
// Texts are found in T("...") calls in the Web project's views and code, and in the fixed labels the
// pages show from other projects (device kinds, device operations, statuses, validation messages).
import { readFileSync, writeFileSync, readdirSync, statSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const repo = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const mw = join(repo, 'src', 'Middleware');
const web = join(mw, 'NextIT.Middleware.Web');
const i18n = join(web, 'Resources', 'i18n');

function walk(dir, out = []) {
  for (const name of readdirSync(dir)) {
    const p = join(dir, name);
    if (statSync(p).isDirectory()) {
      if (!['bin', 'obj', 'wwwroot', 'Resources'].includes(name)) walk(p, out);
    } else if (/\.(cs|cshtml)$/.test(name)) out.push(p);
  }
  return out;
}

const unescape = (s) => s.replace(/\\"/g, '"').replace(/\\\\/g, '\\');
const keys = new Set();
const add = (s) => {
  const k = unescape(s);
  if (k && /[A-Za-z]/.test(k)) keys.add(k);
};
const STR = '"((?:[^"\\\\]|\\\\.)*)"';

for (const file of walk(web)) {
  const src = readFileSync(file, 'utf8');
  for (const m of src.matchAll(new RegExp('\\b(?:T|Js)\\(\\s*' + STR, 'g'))) add(m[1]);
  // T(a ? "x" : "y")
  for (const m of src.matchAll(new RegExp('\\bT\\([^()"]*\\?\\s*' + STR + '\\s*:\\s*' + STR + '\\s*[),]', 'g'))) { add(m[1]); add(m[2]); }
  // labels passed to T(label) from tuples: ("key", "Label")
  if (file.endsWith('Index.cshtml') && file.includes('Devices')) for (const m of src.matchAll(new RegExp('\\("\\w+",\\s*' + STR + '\\)', 'g'))) add(m[1]);
  // [Display(Name = "...")], ErrorMessage = "...", validation yield returns and switch texts in models
  for (const m of src.matchAll(new RegExp('(?:Name|ErrorMessage)\\s*=\\s*' + STR, 'g'))) add(m[1]);
  if (file.includes('Localization')) for (const m of src.matchAll(new RegExp('=>\\s*' + STR, 'g'))) add(m[1]);
  if (file.endsWith('DatabaseForm.cs')) for (const m of src.matchAll(new RegExp('yield return \\([^,]+,\\s*' + STR, 'g'))) add(m[1]);
  if (file.endsWith('AccessModels.cs')) for (const m of src.matchAll(/Weekdays = \[([^\]]+)\]/g)) for (const v of m[1].matchAll(/"([^"]+)"/g)) add(v[1]);
}

// Fixed labels from other projects that the pages pass through T(...).
const core = (p) => readFileSync(join(mw, p), 'utf8');
for (const m of core('NextIT.Middleware.Core/Devices/DeviceKinds.cs').matchAll(/\(\w+,\s*"([^"]+)"\)/g)) add(m[1]);
for (const m of core('Adapters/NextIT.Adapters.ZKTeco/ZkPushProtocol.cs').matchAll(/new\("[\w-]+",\s*"([^"]+)",\s*"([^"]+)"/g)) { add(m[1]); add(m[2]); }
for (const m of core('NextIT.Middleware.Infrastructure/Security/UserService.cs').matchAll(/return \$?"([^"]+)";/g))
  add(m[1].replace(/\{MinPasswordLength\}/, '{0}'));
for (const f of ['Entities/Device.cs', 'Entities/DeviceCommand.cs', 'Entities/Users.cs'])
  for (const m of core('NextIT.Middleware.Core/' + f).matchAll(/enum (DeviceStatus|CommandStatus|UserStatus|EnrollmentStatus)\s*\{([^}]+)\}/g))
    for (const v of m[2].matchAll(/(\w+)\s*=/g)) add(v[1]);
for (const k of ['Admin', 'Operator', 'User', 'Push', 'Pull', 'Information', 'Warning', 'Error', 'Fatal', 'Finger', 'Face', 'Palm', 'Card', 'Password']) add(k);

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
  const out = { _about: en._about ?? 'English texts of NextIT Bridge. Change the right-hand side to reword a text; the left-hand side is the key used in the code.' };
  for (const k of sorted) out[k] = en[k] ?? k;
  writeFileSync(join(i18n, 'en.json'), JSON.stringify(out, null, 2) + '\n');
  console.log(`en.json: ${sorted.length} texts`);
}
if (process.argv.includes('--missing')) writeFileSync(join(repo, 'bridge-i18n-missing.json'), JSON.stringify(Object.fromEntries(missing.map((k) => [k, ''])), null, 2));

console.log(`${sorted.length} texts, ${missing.length} missing in ar.json, ${unused.length} in ar.json not used any more.`);
if (!process.argv.includes('--missing')) {
  for (const k of missing) console.log('  missing: ' + k);
  for (const k of unused) console.log('  unused:  ' + k);
}
process.exit(missing.length ? 1 : 0);
