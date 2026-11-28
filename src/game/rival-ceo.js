import book from '../data/tables/rival_ceo.json' with { type: 'json' };
import { RIVALS } from '../data/defs.js';
import { fill } from '../data/text.js';
import { localize } from '../i18n/tables.js';
import { applyFx, clamp, cond, news, rivalName, rivalOf, rnd } from './engine.js';

localize('rival_ceo', book);
const { MOVES, PROFILES, RULES, LABELS } = book;
const rule = key => RULES[key].value;
const budget = r => r.budget ?? rule('initialBudget');
const trust = r => r.trust ?? PROFILES[r.id].trust;

export function initialRivalCeo(id) {
  return { budget: rule('initialBudget'), trust: PROFILES[id].trust, moves: {} };
}

function available(S, r) {
  if (S.over || !r || !PROFILES[r.id] || r.moves?.[S.t]) return [];
  return Object.values(MOVES).filter(move => {
    if (budget(r) < move.cost || !cond(S, move.when)) return false;
    for (let age = 1; age <= move.cd; age++) {
      if (r.moves?.[S.t - age] === move.id) return false;
    }
    return true;
  });
}

// A decision provider receives copies. Only the ID and the month come back.
export function rivalActionMenu(S, rivalId) {
  return structuredClone(available(S, rivalOf(S, rivalId)));
}

export function executeRivalAction(S, rivalId, actionId, month) {
  if (month !== S.t) return false;
  const r = rivalOf(S, rivalId);
  const move = available(S, r).find(row => row.id === actionId);
  if (!move) return false;
  const ctx = { rival: rivalId };
  applyFx(S, move.fx, ctx);
  if (S.upstream === rivalId) applyFx(S, move.upstreamFx, ctx);
  r.budget = Math.min(rule('budgetCap'), budget(r) - move.cost + rule('monthlyIncome'));
  r.trust = clamp(trust(r) + move.trust, -rule('relationLimit'), rule('relationLimit'));
  (r.moves ??= {})[month] = actionId;
  news(S, fill(move.text, { 对手: rivalName(r) }));
  Object.assign(S.log[0], { rivalId, actionId });
  return true;
}

function decide(r, menu, roll) {
  if (budget(r) <= rule('reserveLine') && menu.some(m => m.id === 'contract')) return 'contract';
  const neutral = rule('neutral'), opinion = r.rel + trust(r);
  const stance = opinion < neutral ? 'hostile' : opinion > neutral ? 'friendly' : null;
  const weight = m => PROFILES[r.id][m.id] * (m.stance === stance ? rule('stanceWeight') : 1);
  let ticket = roll * menu.reduce((sum, m) => sum + weight(m), 0);
  for (const move of menu) {
    ticket -= weight(move);
    if (ticket < 0) return move.id;
  }
  return menu.at(-1).id;
}

export function runRivalTurn(S) {
  // Fork the monthly RNG. Merely choosing actions must not reroll other events.
  const stream = { rs: S.rs };
  for (const rival of S.rivals) {
    const roll = rnd(stream), menu = available(S, rival);
    if (menu.length) executeRivalAction(S, rival.id, decide(rival, menu, roll), S.t);
  }
}

export function rivalCeoView(r) {
  const last = Object.keys(r.moves ?? {}).at(-1);
  const move = MOVES[r.moves?.[last]];
  return {
    style: RIVALS.find(row => row.id === r.id).style,
    recent: move ? fill(LABELS.recent.text, { 月份: last, 行动: move.name }) : LABELS.pending.text,
    opinion: fill(LABELS.opinion.text, { 好感: r.rel, 信任: trust(r) }),
  };
}

export function rivalLogText(S, entry) {
  const move = MOVES[entry.actionId];
  return move ? fill(move.text, { 对手: rivalName(rivalOf(S, entry.rivalId)) }) : entry.msg;
}
