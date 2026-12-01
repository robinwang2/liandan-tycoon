// 结局平衡探针（不进对拍）：node tools/ending-probe.mjs [局数] [--persona]
//   默认：和 sim/对拍同一个机器人，看结局分布和各结局「机会」出现率
//   --persona：模拟一群玩家（成长型 / 见好就卖 / 冲 AGI / 稳健小公司），且没人会在董事会突袭时主动「体面退场」
import * as G from '../src/game/engine.js';
import { execute } from './parity/operations.mjs';
import { setups, mkSetup, drain, playMonth, tap } from './bot.mjs';
const N = +(process.argv[2] || 300), persona = process.argv.includes('--persona'), fix = persona || process.argv.includes('--fix');
const seen = {}, ends = {}, byP = {}; let games = 0;
const gaps = [], ipoT = [], val72 = [];
let cur;
const rnd = () => Math.random();
tap.dialog = (S, d) => { if (d.id) cur.d.add(d.id); };
if (fix) tap.operation = (op, S, args, d) => {
  if (op === 'choose' && d && cur) {
    const ok = d.options.map((o, i) => i).filter(i => !d.options[i].disabled), lab = i => d.options[i].label;
    let k = args[1];
    if (d.id === 'coup') k = ok.find(i => S.morale >= 62 ? /发动/.test(lab(i)) : /摊牌/.test(lab(i))) ?? k;
    if (cur.p === 'seller' && d.id === 'acq_offer' && S.stage >= 3) k = ok.find(i => /卖了/.test(lab(i))) ?? k;
    if (cur.p === 'seller' && d.id === 'acquihire') k = ok.find(i => /接受/.test(lab(i))) ?? k;
    args = [args[0], k];
  }
  return execute(op, S, args, d);
};
const PERSONAS = [['grow', 60], ['seller', 15], ['agi', 15], ['small', 10]];
for (let i = 0; i < N; i++) {
  const style = ['clean', 'shady', 'advice'][i % 3];
  let p = 'grow', r = (i * 0.6180339) % 1 * 100;
  if (persona) for (const [k, w] of PERSONAS) { if (r < w) { p = k; break; } r -= w; }
  const mode = p === 'agi' ? (i % 2 ? 'agi_good' : 'agi_bad') : p === 'small' ? 'small' : null;
  const pool = p === 'agi' ? setups.filter(s => s.route === 'model') : setups, s = pool[i % pool.length];
  const S = G.newGame(mkSetup(s, style), {});
  cur = { d: new Set(), gap: -99, p };
  drain(S, null, style === 'shady', mode);
  let g = 0;
  while (!S.over && g++ < 80) {
    if (S.ownModel) cur.gap = Math.max(cur.gap, G.myCap(S) - G.frontier(S.t));
    playMonth(S, p === 'small' ? 'clean' : style, mode);
  }
  games++; ends[S.over.id] = (ends[S.over.id] || 0) + 1;
  const b = (byP[p] ??= { n: 0, e: {} }); b.n++; b.e[S.over.id] = (b.e[S.over.id] || 0) + 1;
  for (const k of cur.d) seen[k] = (seen[k] || 0) + 1;
  gaps.push(cur.gap);
  if (S.over.id === 'ipo') ipoT.push(S.t);
  if (S.t > 72) val72.push(G.valuation(S));
}
const pct = (c, n = games) => (c / n * 100).toFixed(1) + '%', fmtE = (e, n) => Object.entries(e).sort((a, b) => b[1] - a[1]).map(([k, c]) => `${k} ${pct(c, n)}`).join(' · ');
console.log('结局', fmtE(ends, games));
if (persona) for (const [k, b] of Object.entries(byP)) console.log(`  [${k}] n=${b.n}`, fmtE(b.e, b.n));
console.log('机会', ['acq_offer', 'acquihire', 'probe', 'agi', 'crackdown', 'coup', 'broke'].map(k => `${k} ${pct(seen[k] || 0)}`).join(' · '));
const q = (a, p) => { a = a.slice().sort((x, y) => x - y); return a[Math.floor(a.length * p)]; };
console.log('自研能力-前沿 最大值 50/90/99:', [0.5, 0.9, 0.99].map(p => q(gaps, p)?.toFixed(1)).join('/'));
console.log('上市月份 10/50/90:', [0.1, 0.5, 0.9].map(p => q(ipoT, p)).join('/'));
console.log('撑满72月局估值(亿) 10/50/90:', [0.1, 0.5, 0.9].map(p => (q(val72, p) / 1e4).toFixed(1)).join('/'), 'n=', val72.length);
