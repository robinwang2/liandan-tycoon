import { mkdirSync, readFileSync, writeFileSync, existsSync } from 'node:fs';
import { resolve, join } from 'node:path';
import { displayFields } from '../../src/i18n/fields.js';
import { historyTemplates } from '../../src/i18n/history-templates.js';
import { english, setLang, tr, units } from '../../src/i18n/index.js';

const source = new URL('../../src/data/tables/', import.meta.url);
function exportEnglish(directory) {
  setLang('en');
  const books = {}, history = new Set();
  for (const book of ['text', 'events', 'actions', 'defs', 'chains', 'ideology_cn', 'ideology_us', 'rival_ceo']) {
    const data = JSON.parse(readFileSync(new URL(book + '.json', source), 'utf8'));
    for (const template of historyTemplates(data)) history.add(template);
    for (const [row, key, raw] of displayFields(book, data)) row[key] = units(tr(raw));
    books[book] = data;
  }
  mkdirSync(directory, { recursive: true });
  const file = join(directory, 'en.json');
  const output = JSON.stringify({ books, catalog: english, history: [...history] });
  if (!existsSync(file) || readFileSync(file, 'utf8') !== output) writeFileSync(file, output);
}

exportEnglish(resolve(process.argv[2] || 'unity/Game/Assets/StreamingAssets/i18n'));
