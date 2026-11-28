// Sixteen region/route/track combinations, nine paired seeds each.
import { seeded } from './parity/operations.mjs';
import { setups, mkSetup, call, playMonth, drain } from './bot.mjs';
import { playFocusMonth } from './focus-bot.mjs';

const count = { advice: {}, focus: {} }, original = Math.random;
try {
  for (const [i, setup] of setups.entries()) for (let n = 0; n < 9; n++) {
    for (const style of Object.keys(count)) {
      Math.random = seeded(1 + n * setups.length + i);
      const S = call('newGame', null, [mkSetup(setup, 'advice'), {}]);
      drain(S, null, false);
      while (!S.over && S.t <= 80) {
        if (style === 'focus') playFocusMonth(S); else playMonth(S, 'advice');
      }
      if (!S.over) throw Error('No ending for ' + JSON.stringify(setup));
      count[style][S.over.id] = (count[style][S.over.id] || 0) + 1;
    }
  }
} finally { Math.random = original; }
const risks = ['bankrupt', 'jail', 'ousted'];
const report = {};
for (const [style, endings] of Object.entries(count)) {
  const total = Object.values(endings).reduce((a, b) => a + b, 0);
  report[style] = { total };
  for (const id of risks) {
    const losses = endings[id] || 0;
    report[style][id] = losses + ' (' + (losses / total * 100).toFixed(2) + '%)';
  }
}
console.table(report);
for (const id of risks) {
  if ((count.focus[id] || 0) > (count.advice[id] || 0)) process.exitCode = 1;
}
