// These sentences can be stored as rendered strings in older saves. Collect
// templates before localize() replaces any of the source fields.
export function historyTemplates(data) {
  const templates = new Set();
  function collect(value) {
    if (typeof value === 'string') {
      if (value.includes('{')) templates.add(value);
    } else if (value && typeof value === 'object') Object.values(value).forEach(collect);
  }
  collect(data.NEWS);
  collect(data.MOVES);
  for (const [key, row] of Object.entries(data.TEXT || {}))
    if (/news|\.note|^ideo\.(bars|buyback\.label|plan\.goal\.|yank\.month)/.test(key)) collect(row);
  return templates;
}
