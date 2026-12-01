import { playerName } from '../data/player-names.js';
import { RAISE_OFFERS } from '../data/actions.js';
import { NAMES, START_YEAR } from '../data/defs.js';
import { dateStr, calendarMonths, eraYearNumber } from '../data/text.js';
import { getLang, english, units } from './index.js';
import { savedTemplates, sourceField } from './tables.js';

const token = /\{([^{}\s]+)\}/g;
const escape = text => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const cache = new Map();

function historyCatalog(lang) {
  if (cache.has(lang)) return cache.get(lang);
  const words = new Map(), staff = new Map(), investors = new Map(), patterns = [];
  function pair(map, zh, en) {
    if (lang === 'en') map.set(zh, en);
    else if (!map.has(en)) map.set(en, zh);
  }
  for (const [zh, en] of Object.entries(english)) pair(words, zh, en);
  const parts = list => list.map((_, index) => sourceField(list, index));
  for (const a of parts(NAMES.sz.a)) for (const b of parts(NAMES.sz.b))
    pair(staff, a + b, english[a] + english[b]);
  for (const offer of RAISE_OFFERS) {
    const label = sourceField(offer, 'label');
    if (!label.startsWith('{') && label.includes('：') && english[label])
      pair(investors, label.split('：')[0], english[label].split(':')[0]);
  }
  for (const zh of savedTemplates) {
    const en = english[zh];
    if (!en) continue;
    // Also match current-language sentences. An English news item may still
    // contain a staff name or date taken from a Chinese save.
    for (const from of new Set(lang === 'en' ? [zh, en] : [en, zh])) {
      const keys = [...from.matchAll(token)].map(m => m[1]);
      const literals = from.split(/\{[^{}\s]+\}/g);
      const pattern = new RegExp('^' + literals.map(escape).join('([\\s\\S]*?)') + '$');
      patterns.push({ prefix: literals[0], pattern, keys, to: lang === 'en' ? en : zh });
    }
  }
  // Try compound notes before a more general template with the same prefix.
  patterns.sort((a, b) => b.prefix.length - a.prefix.length || b.pattern.source.length - a.pattern.source.length);
  const catalog = { words, staff, investors, patterns };
  cache.set(lang, catalog);
  return catalog;
}

function historicalDate(value) {
  // 旧存档里存的是公历（2023年10月）或「大模型历N年」，新存档是「元年 / 二年……」；统一换成当前纪年显示。
  const era = /^((?:元|[一二三四五六七八九十]+)年)(\d{1,2})月$/.exec(value);
  if (era) { const y = eraYearNumber(era[1]), m = +era[2]; return y > 0 && m > 0 && m <= 12 ? dateStr((y - 1) * 12 + m) : value; }
  const zh = /^(大模型历)?(\d+)年(\d{1,2})月$/.exec(value);
  const en = /^([A-Z][a-z]{2})(, MY |, Year | )(\d+)$/.exec(value);
  if (!zh && !en) return value;
  const year = zh ? +zh[2] : +en[3], month = zh ? +zh[3] : calendarMonths.indexOf(en[1]) + 1;
  const firstYear = zh?.[1] || en?.[2] === ', MY ' || en?.[2] === ', Year ' ? 1 : START_YEAR;
  return month > 0 && month <= 12 ? dateStr((year - firstYear) * 12 + month) : value;
}

export function displayStaffName(name) {
  return historyCatalog(getLang()).staff.get(name) ?? name;
}

export function historyText(state, raw) {
  const { words, investors, patterns } = historyCatalog(getLang());
  function render(value, depth) {
    if (words.has(value)) return words.get(value);
    if (depth < 4) for (const { prefix, pattern, keys, to } of patterns) {
      if (!value.startsWith(prefix)) continue;
      const m = pattern.exec(value);
      if (!m) continue;
      return to.replace(token, (_, key) => {
        const v = m[keys.indexOf(key) + 1];
        if (key === '公司' || key === 'co') return playerName(state, 'coName');
        if (key === 'me') return playerName(state, 'name');
        if (key === '名字' || key === 'staff') return displayStaffName(v);
        if (key === '日期') return historicalDate(v);
        if (key === '机构' && investors.has(v)) return investors.get(v);
        if (key === 'model' || (key === '模型' && !keys.includes('对手'))) {
          const name = playerName(state, 'modelName');
          const version = /^(.*)(-\d+)$/s.exec(v);
          if (version && [state.co.modelName, name, english[state.co.modelName]].includes(version[1]))
            return name + version[2];
          return v;
        }
        return render(v, depth + 1);
      });
    }
    return units(value);
  }
  return render(raw, 0);
}
