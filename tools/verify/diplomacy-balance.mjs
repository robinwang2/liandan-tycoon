// Paired seeds: both CEOs follow the same clean operating policy. Only diplomacy differs.
import assert from 'node:assert/strict';
import { newGame } from '../../src/game/engine.js';
import { allied, diplomaticMenu, executeDiplomacy } from '../../src/game/diplomacy.js';
import { ENDINGS } from '../../src/data/defs.js';
import { setups, mkSetup, drain, playMonth } from '../bot.mjs';
import { seeded } from '../parity/operations.mjs';

const counts={alliance:{},betrayal:{}}, paired={bothWin:0,allianceOnly:0,betrayalOnly:0,bothLose:0};
const plays={alliance:{},betrayal:{}};
function choose(state,style) {
  const menu=diplomaticMenu(state,'player');
  const pact=state.diplomacy.pacts.find(p=>p.until>state.t && p.members.includes('player'));
  if (pact && style==='betrayal') {
    return menu.find(m=>m.id.startsWith('dip/poach/') && allied(state,'player',m.id.split('/')[2]));
  }
  if (pact) return menu.find(m=>m.id.startsWith('dip/approve/'));
  return menu.find(m=>m.id.startsWith('dip/accept/')) ?? menu.find(m=>m.id.startsWith('dip/join/'))
      ?? menu.find(m=>m.id.startsWith('dip/ally/') && m.id.includes('/compact/'));
}
for (const [i,setup] of setups.entries()) for (let seed=0;seed<8;seed++) {
  const wins=[];
  for (const style of ['alliance','betrayal']) {
    Math.random=seeded(i*100+seed);
    const state=newGame(mkSetup(setup,'clean'),{});
    drain(state,null,false);
    while (!state.over) {
      const offer=choose(state,style);
      if (offer) {
        const breaches=state.diplomacy.counts.breach ?? 0;
        assert.ok(executeDiplomacy(state,'player',offer.id,state.t));
        const action=offer.id.split('/')[1];
        if (action==='poach') assert.equal(state.diplomacy.counts.breach,breaches+1);
        plays[style][action]=(plays[style][action]??0)+1;
      }
      playMonth(state,'clean');
    }
    const ending=state.over.id;
    counts[style][ending]=(counts[style][ending]??0)+1;
    wins.push(!!ENDINGS[ending].good);
  }
  paired[wins[0]?(wins[1]?'bothWin':'allianceOnly'):(wins[1]?'betrayalOnly':'bothLose')]++;
}
console.log(JSON.stringify({counts,paired,plays},null,2));
assert.ok(plays.betrayal.poach>0 && paired.allianceOnly>0 && paired.betrayalOnly>0);
