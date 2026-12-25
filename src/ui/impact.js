// 「这一下带来了什么」：操作前后各看一眼（look），比出直接变了哪些数、下个月会因此怎样。
// 只读状态，不碰随机数；存的是原始数值，画的时候才变成文字，所以中英切换不会留下旧语言。
// 文字在 文本.xlsx「界面」的 impact.*（why = 这个数有什么用，fc = 对接下来的影响）。
import * as G from '../game/engine.js';
import { text, hasText } from '../data/text.js';
import { chipOpen, isOpen } from '../game/tutorial-access.js';
import { markSpecial, unmark } from '../game/save-slots.js';

export const look = S => ({ users: S.users, quality: S.quality, stats: G.statSnap(S), next: G.forecast(S) });

// 「点了会怎样」：在一份副本上真做一遍，比前后。真正的局面和随机数都不动。
// 掷检定的、要弹窗再选的行动说不准，返回 null
export function preview(S, act) {
  const copy = unmark(JSON.parse(JSON.stringify(S, markSpecial))), a = look(copy), r = act(copy);
  return !r || r.dialog || r.err ? null : { a, b: look(copy) };
}

// 用户数以万计，刚开局时一次操作只差几百人：不到 10 万就写到个位，免得前后看着一样
export function people(x, sign = false) {
  const n = Math.round(Math.abs(x) * 1e4 / 10) * 10, body = n < 1e5 ? n.toLocaleString('en-US') : G.fmtUsers(Math.abs(x));
  return (x < 0 && n ? '-' : sign && n ? '+' : '') + body;
}
const months = v => (v >= 99 ? text('ui.top.profit') : text('impact.months', { 月数: v < 10 ? v.toFixed(1) : Math.floor(v) }));
const signed = d => v => (v > 0 ? '+' : '') + v.toFixed(d);

// [键, 涨是好事 1 / 坏事 -1, 怎么写, 教学里什么时候才讲]
const NEXT = [
  ['grow', 1, () => v => people(v, true), () => true],
  ['rev', 1, S => v => G.money(S, v), () => true],
  ['cost', -1, S => v => G.money(S, v), () => true],
  ['runway', 1, () => months, () => true],
  ['polish', 1, () => signed(1), () => true],
  ['train', 1, () => signed(2), S => isOpen(S, 'model')],
  ['outage', -1, () => v => Math.round(v * 100) + '%', S => isOpen(S, 'model')],
  ['val', 1, S => v => G.money(S, v), S => chipOpen(S, 'val')],
];
// 接下来会怎样：只留看得出差别的，按变化幅度挑前几条
export function nextRows(S, a, b, max = 3) {
  // 体验刚变过时，「每月变化」只是跟着天花板挪了一点，说了反而添乱
  return NEXT.filter(r => r[3](S) && !(r[0] === 'polish' && a.quality !== b.quality)).map(([k, pol, format]) => {
    const f = format(S), x = Math.min(a.next[k], k === 'runway' ? 99 : Infinity), y = Math.min(b.next[k], k === 'runway' ? 99 : Infinity);
    return { k, name: text('impact.fc.' + k), from: f(x), to: f(y), good: (y - x) * pol > 0, size: Math.abs(y - x) / Math.max(Math.abs(x), Math.abs(y), 1e-9) };
  }).filter(r => r.from !== r.to && r.size >= 0.01).sort((x, y) => y.size - x.size).slice(0, max);
}
// 直接变了什么：改前 → 改后，外加一句这个数有什么用
export function statRows(S, a, b) {
  return G.statDiff(S, a.stats, b.stats).map(c => ({
    ...c, from: c.k === 'users' ? people(c.from) : c.from, to: c.k === 'users' ? people(c.to) : c.to,
    why: hasText('impact.why.' + c.k) ? text('impact.why.' + c.k) : '',
  }));
}
