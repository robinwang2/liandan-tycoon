import { readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { parseAst } from 'vite';
import { readTables, TABLE_DIR, JSON_DIR } from './tables/lib/convert.mjs';

const legacy = new RegExp(JSON.parse(readFileSync(new URL('./visual/rebrand-pattern.json',import.meta.url), 'utf8')), 'i');
const errors = new Set();
const read = file => readFileSync(file, 'utf8');
function check(source, value) {
  // Braced table references and format arguments are resolved before rendering.
  const visible = value.replace(/\{[^{}\s]+\}/g, '');
  if (legacy.test(visible)) errors.add(source + ' → ' + visible.trim().slice(0, 125));
}

function table(data, source) {
  function visit(value, keys) {
    const key = keys.at(-1), group = keys[0];
    if (typeof value === 'string') {
      if (['id','art','file','prop','src','path','resource','key','zh'].includes(key)) return;
      if (group === 'SOURCES' && key === 'prompt') return; // Original asset provenance.
      if (group.endsWith('_DOC') || ['SHEET','CAT_ART'].includes(group)) return;
      if (key === 'text' && /\.(?:icon|art)$/.test(keys[1]) && value === 'furnace') return;
      check(source + '/' + keys.join('/'), value);
    } else if (value && typeof value === 'object') {
      for (const [k, child] of Object.entries(value)) visit(child, [...keys,k]);
    }
  }
  visit(data, []);
}

const { data, errors: workbookErrors } = await readTables(TABLE_DIR);
for (const message of workbookErrors) errors.add(message);
for (const [book, rows] of Object.entries(data)) {
  table(rows, 'xlsx/' + book);
  table(JSON.parse(read(path.join(JSON_DIR,book+'.json'))), 'json/' + book);
}
for (const file of readdirSync('src/i18n/en')) {
  for (const [zh,en] of Object.entries(JSON.parse(read('src/i18n/en/'+file)))) {
    check(file, zh); check(file, en);
  }
}

function* files(dir) {
  for (const entry of readdirSync(dir,{withFileTypes:true})) {
    const name = path.join(dir,entry.name);
    if (entry.isDirectory() && entry.name !== 'Editor') yield* files(name);
    else if (entry.isFile()) yield name;
  }
}

const codeKey = /^(?:furnace|[\w.-]*\.furnace(?:\.[\w.-]+)?|furnace\.[\w.-]+|丹炉最少|丹炉月份|火候门槛)$/;
// Also scan words split across adjacent string constants ("fur" + "nace").
function constantText(node) {
  if (node.type === 'Literal' && typeof node.value === 'string') return node.value;
  if (node.type === 'BinaryExpression' && node.operator === '+') {
    const left = constantText(node.left), right = constantText(node.right);
    if (left !== undefined && right !== undefined) return left + right;
  }
}
function js(node, file, parent) {
  if (!node || typeof node !== 'object') return;
  if (node.type === 'Literal' && typeof node.value === 'string') {
    const userCopy = ['tr','fill','alert'].includes(parent?.callee?.name)
      || ['name','title','label','text','desc','hint'].includes(parent?.key?.name);
    if (userCopy || !codeKey.test(node.value)) check(file, node.value);
  } else if (node.type === 'BinaryExpression' && node.operator === '+') {
    const value = constantText(node);
    if (value !== undefined) check(file, value);
  } else if (node.type === 'TemplateElement') {
    check(file, node.value.raw.replace(/\bclass="[^"]*(?:"|$)/g,''));
  }
  for (const child of Object.values(node)) {
    if (Array.isArray(child)) child.forEach(n=>js(n,file,node));
    else if (child?.type) js(child,file,node);
  }
}
function markup(file, source) {
  check(file,source.replace(/<!--[\s\S]*?-->|\/\*[\s\S]*?\*\//g,'')
    .replace(/<style\b[^>]*>[\s\S]*?<\/style>/gi,'')
    .replace(/<script\b[^>]*>([\s\S]*?)<\/script>/gi,(_,script)=>{ js(parseAst(script),file); return ''; })
    .replace(/\s(?:class|id|name)="[^"]*"/g,''));
  for (const m of source.matchAll(/\bcontent\s*:\s*(["'])(.*?)\1/g)) check(file,m[2]);
}

for (const file of [...files('src'),...files('classic/src')]) {
  if (file.endsWith('.js')) js(parseAst(read(file)),file);
  if (file.endsWith('.css')) for (const m of read(file).matchAll(/\bcontent\s*:\s*(["'])(.*?)\1/g)) check(file,m[2]);
}
for (const dir of ['.','classic']) for (const file of readdirSync(dir)) {
  if (!file.endsWith('.html')) continue;
  const source = read(path.join(dir,file));
  if (file.endsWith('-3A.html') || file.endsWith('-经典版.html')) {
    check('package filename',file);
    check(file,source.match(/<title>(.*?)<\/title>/i)?.[1] || '');
  } else markup(file,source);
}
for (const dir of ['unity/Kernel','unity/Game/Assets/Shell','unity/Game/Assets/CeoRuntime']) for (const file of files(dir)) {
  if (file.endsWith('.uxml')) markup(file,read(file));
  if (!file.endsWith('.cs')) continue;
  // Match literals and comments together so quoted text in comments is ignored.
  const source = read(file);
  for (const m of source.matchAll(/\/\/[^\n]*|\/\*[\s\S]*?\*\/|"(?:\\.|[^"\\\n])*"(?:\s*\+\s*"(?:\\.|[^"\\\n])*")*/g)) {
    if (!m[0].startsWith('"')) continue;
    const v = m[0].slice(1,-1).replace(/"\s*\+\s*"/g,'');
    // Windows DPAPI blob description, stored with the local provider key.
    if (v === 'Liandan' && source.slice(0,m.index).endsWith('CryptProtectData(ref input,')) continue;
    // These prefixes are machine-read markers in the editor/player capture logs.
    if (/^Liandan (?:audio coverage|audio prefs|audiotest|autoplay|slot round trip|eggs|A\/B|Render|batch1 A\/B|theme fx)\b/.test(v)) continue;
    if (['model furnace upstream sprint vam over','furnace-widget'].includes(v)) continue;
    if (codeKey.test(v)) continue;
    if (['火候','丹炉'].includes(v) && source[m.index + m[0].length] === ',') continue;
    check(file,v);
  }
}
for (const [key, languages] of Object.entries(JSON.parse(read('unity/Game/Assets/Shell/Resources/InterfaceText.json'))))
  for (const [lang, value] of Object.entries(languages)) check('InterfaceText/'+key+'/'+lang, value);
check('Unity productName',read('unity/Game/ProjectSettings/ProjectSettings.asset').match(/^  productName: (.+)$/m)?.[1] || '');
if (errors.size) { console.error([...errors].join('\n')); process.exitCode=1; }
else console.log('Rebrand OK · workbooks, exported tables, English catalogs, web and Unity presentation');
