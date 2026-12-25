// 前期手感探针（不进对拍）：node tools/early-probe.mjs [每组局数]
// 量两件事：① 不操作和照「本月要事」做，24 个月里差多少、什么时候见底；② 每个行动做一次，下个月新增用户多几成。
import * as G from '../src/game/engine.js';
import * as A from '../src/game/actions.js';
import { mkSetup, drain, call, tap } from './bot.mjs';
import { playFocusMonth } from './focus-bot.mjs';

const N = +(process.argv[2] || 80), MONTHS = [2, 6, 12, 24], ACTS = ['code', 'hype', 'ads', 'paper', 'goodpr', 'teambuild', 'pie'];
const median = a => a.slice().sort((p, q) => p - q)[a.length >> 1] ?? NaN, pct = n => Math.round(n / N * 100) + '%';
let x = 1; Math.random = () => (x = x * 48271 % 2147483647) / 2147483647;      // 固定种子：改参数前后比的是同一批开局
let broke = 0; tap.dialog = (S, d) => { if (d.id === 'broke') broke++; };
function start(route, i) {
  x = (i + 1) * 7919 + 13;
  const S = G.newGame({ ...mkSetup({ region: i % 2 ? 'sz' : 'bay', route, track: 'chat' }, 'clean'), tutorial: true }, {});
  drain(S, null, false); return S;
}
const idle = S => { call('endMonth', S); drain(S, null, false); };

for (const route of ['model', 'app']) {
  console.log(route === 'model' ? '\n自研模型路线' : '\n应用路线');
  for (const [name, play] of [['不操作', idle], ['照提示做', playFocusMonth]]) {
    const rows = {}, first = [];
    for (let i = 0; i < N; i++) {
      const S = start(route, i); let low = 99; broke = 0;
      for (let m = 1; m <= 24 && !S.over; m++) {
        play(S); if (broke && low === 99) low = m;
        if (!S.over && MONTHS.includes(m)) (rows[m] ??= []).push([S.users, S.cash, S.quality]);
      }
      first.push(low);
    }
    console.log(`  ${name}：`, MONTHS.map(m => `${m} 月末 ${median(rows[m].map(r => r[0])).toFixed(1)} 万用户、${median(rows[m].map(r => r[1])).toFixed(0)} 万现金、体验 ${median(rows[m].map(r => r[2])).toFixed(0)}`).join('；'), `；钱见过底 12 个月内 ${pct(first.filter(f => f <= 12).length)}、24 个月内 ${pct(first.filter(f => f <= 24).length)}`);
  }
  for (const t of [1, 6]) {
    const gain = {};
    for (let i = 0; i < N; i++) {
      const S = start(route, i);
      for (let m = 1; m < t && !S.over; m++) playFocusMonth(S);
      if (S.over) continue;
      S.ap = 7; S.cash += 500; S.cd = {};
      const before = G.forecast(S).grow;
      for (const id of ACTS) {
        const c = structuredClone(S), r = A.perform(c, id);
        if (r && !r.dialog && r.ok !== false) (gain[id] ??= []).push((G.forecast(c).grow + c.users - S.users - before) / Math.abs(before) * 100);
      }
    }
    console.log(`  第 ${t} 个月做一次，下月新增用户：`, Object.entries(gain).map(([id, a]) => `${A.ACT[id].name} ${median(a) >= 0 ? '+' : ''}${median(a).toFixed(0)}%`).join(' · '));
  }
}
