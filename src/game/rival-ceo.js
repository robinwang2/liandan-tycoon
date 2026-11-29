import { betray, marketRate, describe, diplomaticNews, diplomaticMenu, executeDiplomacy, treeDiplomacy } from './diplomacy.js';
import book from '../data/tables/rival_ceo.json' with { type: 'json' };
import { RIVALS } from '../data/defs.js';
import { fill } from '../data/text.js';
import { localize } from '../i18n/tables.js';
import { displayStaffName, historyText } from '../i18n/history-text.js';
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
  return Object.values(MOVES).map(move => move.id === 'compute' ? {...move,cost:move.cost*marketRate(S,r.id,'gpu')} : move).filter(move => {
    if (move.id === 'poach' && S.diplomacy && S.t >= rule('dipStart')) return false;
    if (budget(r) < move.cost || !cond(S, move.when)) return false;
    for (let age = 1; age <= move.cd; age++) {
      if (r.moves?.[S.t - age] === move.id) return false;
    }
    return true;
  });
}

// A decision provider receives copies. Only the ID and the month come back.
export function rivalActionMenu(S, rivalId) {
  if (!rivalOf(S,rivalId)) return [];
  return structuredClone([...available(S, rivalOf(S, rivalId)), ...diplomaticMenu(S,rivalId)]);
}

export function executeRivalAction(S, rivalId, actionId, month) {
  if (month !== S.t || typeof actionId!=='string') return false;
  const r = rivalOf(S, rivalId);
  if (actionId.startsWith('dip/')) return !!r && executeDiplomacy(S,rivalId,actionId,month);
  const move = available(S, r).find(row => row.id === actionId);
  if (!move) return false;
  const ctx = { rival: rivalId };
  if (S.diplomacy && actionId === 'leak') betray(S,rivalId,'player');
  applyFx(S, move.fx, ctx);
  if (S.upstream === rivalId) applyFx(S, move.upstreamFx, ctx);
  r.budget = Math.min(rule('budgetCap'), budget(r) - move.cost + rule('monthlyIncome') * (actionId==='contract'?marketRate(S,r.id,'eco'):1));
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
    if (menu.length) executeRivalAction(S, rival.id, treeDiplomacy(S,rival,roll) ?? decide(rival, menu, roll), S.t);
  }
}

export function rivalCeoView(r,S) {
  const last = Object.keys(r.moves ?? {}).at(-1);
  const id=r.moves?.[last], move = MOVES[id];
  const action=move?.name ?? (S && id?.startsWith('dip/') ? describe(S,id) : null);
  return {
    style: RIVALS.find(row => row.id === r.id).style,
    recent: action ? fill(LABELS.recent.text, { 月份: last, 行动: action }) : LABELS.pending.text,
    opinion: fill(LABELS.opinion.text, { 好感: r.rel, 信任: trust(r) }),
  };
}

export function rivalLogText(S, entry) {
  if (entry.diplomatic) {
    const receipt = entry.diplomatic;
    return diplomaticNews(S, { ...receipt, name: displayStaffName(receipt.name) });
  }
  const move = MOVES[entry.actionId];
  return move ? fill(move.text, { 对手: rivalName(rivalOf(S, entry.rivalId)) }) : historyText(S, entry.msg);
}
