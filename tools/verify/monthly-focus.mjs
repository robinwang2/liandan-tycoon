import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { writeFileSync, unlinkSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { randomUUID } from 'node:crypto';
import { addDirt } from '../../src/game/engine.js';
import { monthlyFocus } from '../../src/game/advice.js';
import { finishFocus } from '../../src/game/monthly-focus.js';
import { advanceTutorial } from '../../src/ui/tutorial.js';
import { seeded } from '../parity/operations.mjs';
import { setups, mkSetup, call, drain, playMonth } from '../bot.mjs';

const records = [];
function sample(S) {
  const state = structuredClone(S), work = structuredClone(state), sequence = [];
  for (;;) {
    const before = JSON.stringify(work), card = monthlyFocus(work);
    assert.equal(JSON.stringify(work), before, 'display mutated state');
    if (!card) { sequence.push({ card }); break; }
    assert.match(card.text, /\d/, card.id);
    const mark = sequence.length % 2 ? card.target : card.id;
    assert(!work.focus?.seen[mark] || work.focus.month !== work.t);
    sequence.push({ card, mark });
    finishFocus(work, mark);
  }
  records.push(JSON.stringify({ state, sequence }));
}

Math.random = seeded(20261128);
const starter = call('newGame', null, [{ ...mkSetup(setups[0]), tutorial: true }, {}]);
advanceTutorial(starter);
assert.equal(monthlyFocus(starter).target, 'act:code');
assert.match(monthlyFocus(starter).title, /老周/);
sample(starter);
finishFocus(starter, 'act:code');
assert.equal(monthlyFocus(starter), null);
assert.equal(monthlyFocus(JSON.parse(JSON.stringify(starter))), null);
starter.t++;
assert.equal(monthlyFocus(starter).target, 'act:code');
starter.ap = 0;
assert.equal(monthlyFocus(starter), null);
sample(starter);
starter.tut.open.team = 1;
starter.ap = 1;
starter.cash = 1e6;
assert.equal(monthlyFocus(starter).id, 'hire');
sample(starter);
starter.cands.length = 0;
assert.equal(monthlyFocus(starter).id, 'code');
sample(starter);
const broke = structuredClone(starter);
delete broke.tut;
broke.cash = 0;
broke.exposedCrime = 100;
addDirt(broke, 'fake_users');
while (monthlyFocus(broke)) {
  const card = monthlyFocus(broke);
  assert.notEqual(card.act, 'wash', 'an unaffordable clean-up is not actionable');
  finishFocus(broke, card.id);
}
sample({ ...broke, focus: undefined });
for (const setup of setups) {
  const S = call('newGame', null, [mkSetup(setup), {}]);
  drain(S, null, false);
  while (!S.over) {
    if (S.t % 4 === 1) sample(S);
    playMonth(S, 'advice');
  }
  sample(S);
}
const file = join(tmpdir(), 'monthly-focus-' + randomUUID() + '.jsonl');
try {
  writeFileSync(file, records.join('\n'));
  execFileSync('dotnet', ['run', '--project', 'unity/KernelCli', '-p:UseSharedCompilation=false',
    '-p:NuGetAudit=false', '--', 'focus-check', file], { stdio: 'inherit' });
} finally { unlinkSync(file); }
