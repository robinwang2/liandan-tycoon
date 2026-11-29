// 引擎、参谋、教学、界面里由代码拼出来的文字。内容在 tables/文本.xlsx 里；改表 → npm run tables → 这里读导出的 JSON。
// 用法：text('news.boom') 或 text('why.cash', { 现金: '$12万' })；第三个参数为真时用「湾区文本」（有的话）。
import { localize } from '../i18n/tables.js';
import T from './tables/text.json' with { type: 'json' };

import params from './tables/params.json' with { type: 'json' };
import { fillRefs } from './refs.js';

import { getLang, tr, trVar, units } from '../i18n/index.js';
localize('text', T);
export const TEXT = T.TEXT;                      // 键 → { text, bay? }
export const fill = (s, v) => units(String(tr(s)).replace(/\{([^{}\s]+)\}/g, (match, key) =>
  v && key in v ? trVar(key, v[key]) : key.split(/[:：]/)[0].includes('.') ? fillRefs(match, { P: params.P }) : match));
export const hasText = key => key in TEXT;
export function text(key, vars, bay = false) {
  const e = TEXT[key];
  if (!e) throw new Error(`tables/文本.xlsx 里没有「${key}」`);
  return fill(bay && e.bay != null ? e.bay : e.text, vars);
}

export const calendarMonths = 'Jan Feb Mar Apr May Jun Jul Aug Sep Oct Nov Dec'.split(' ');
// 纪年：开局为「元年」，之后「二年」「三年」……（英文 Year 1、Year 2）。内核仍按月份序号计算，这里只管显示。
const ERA_DIGITS = ['', '一', '二', '三', '四', '五', '六', '七', '八', '九'];
export function eraYear(year) {
  if (year <= 1) return '元年';
  const tens = Math.floor(year / 10), ones = year % 10;
  const t = tens === 0 ? '' : (tens === 1 ? '十' : ERA_DIGITS[tens] + '十');
  return t + ERA_DIGITS[ones] + '年';
}
export function eraYearNumber(label) {
  if (label === '元年' || label === '元') return 1;
  const s = label.replace(/年$/, '');
  if (/^\d+$/.test(s)) return +s;
  const d = c => ERA_DIGITS.indexOf(c);
  if (s === '十') return 10;
  if (s.startsWith('十')) return 10 + d(s[1]);
  if (s.includes('十')) { const [a, b] = s.split('十'); return d(a) * 10 + (b ? d(b) : 0); }
  return d(s);
}
export function dateStr(turn) {
  const year = Math.floor((turn - 1) / 12) + 1, month = (turn - 1) % 12;
  return getLang() === 'en' ? calendarMonths[month] + ', Year ' + year : text('date', { 年: eraYear(year), 月: month + 1 });
}
