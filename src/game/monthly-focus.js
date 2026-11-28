import * as G from './engine.js';
import { ACT, actionState, actName, washTargets, washFee } from './actions.js';
import { isOpen, actOpen, ltabOpen, rtabOpen, rightOpen } from './tutorial-access.js';
import { DIRT, P } from '../data/defs.js';
import { text } from '../data/text.js';

// Per-save, per-month acknowledgements. Viewing a card never writes to the save.
export function finishFocus(S, key) {
  if (S.focus?.month !== S.t) S.focus = { month: S.t, seen: {} };
  S.focus.seen[key] = true;
}

function urgency(S, h) {
  const deficit = (value, line) => 1 - value / line;
  switch (h.id) {
    case 'cash': return deficit(G.runway(S), P['advice.cash.runway']);
    case 'price': return deficit(G.runway(S), P['advice.raise.short']);
    case 'coup': return deficit(S.rep, P['advice.coup.rep']);
    case 'morale': return deficit(S.morale, P['advice.morale.line']);
    case 'crime': return S.exposedCrime / P['scandal.probeLine'];
    case 'dirt': return G.leakRisk(S);
    case 'reg': return S.reg / P['reg.max'];
    case 'outage': return deficit(S.gpu, G.inferNeed(S));
    case 'vam': return deficit(S.vam.due - S.t, P['advice.vam.months']);
    case 'raise': return Math.max(P['focus.opportunity'], deficit(G.runway(S), P['advice.raise.short']));
    case 'ipo': return 1;
    case 'code': return 0;
    case 'hype': return deficit(S.hype, P['advice.hype.line']);
    case 'rep': return deficit(S.rep, P['advice.rep.line']);
    default:
      if (h.id.startsWith('proj-')) {
        const project = S.projects.find(p => p.uid === h.id.slice(5));
        return deficit(project.due - S.t, P['advice.proj.months']);
      }
      return P['focus.opportunity'];
  }
}

const weights = { cash: 'cashWeight', coup: 'boardWeight', crime: 'crimeWeight', vam: 'deadlineWeight' };
const alternatives = { morale: ['teambuild', 'pie'], vam: ['ads', 'hype'], reg: ['lobby', 'goodpr'] };

export function selectFocus(S, hints) {
  const seen = S.focus?.month === S.t ? S.focus.seen : {};
  const ready = id => !seen['act:' + id] && actOpen(S, id) && ltabOpen(S, ACT[id].tab)
    && (!ACT[id].show || ACT[id].show(S)) && !actionState(S, ACT[id]).why;
  const loss = G.costs(S).total - G.revenue(S).total;
  if (loss > 0 && S.policies.price !== 'premium') hints.push({
    id: 'price', lv: G.runway(S) < P['advice.cash.runway'] ? 'bad' : 'gold',
    hl: 'pol:price:premium', go: { ltab: 'ops' }, title: text('focus.price'),
    text: text('focus.pricing', { 亏损: G.money(S, loss) }),
  });
  if (S.quality < P['focus.codeQuality']) hints.push({
    id: 'code', act: 'code', lv: 'warn', text: text('focus.code', { 体验: Math.round(S.quality) }),
  });

  let best = null;
  for (const h of hints) {
    if (seen[h.id]) continue;
    let act = h.act, target = h.hl, title = h.title, reason = h.text;
    // Legacy advice may have picked an action which costs too much AP or is still locked.
    if (h.id === 'raise') {
      const after = S.equity * P['advice.raise.dilute'];
      const vulnerable = S.rep < P['coup.rep'] || S.morale < P['coup.morale'] || S.exposed >= P['coup.exposed'];
      if (after < P['coup.equityLow'] || (after < P['coup.equity'] && vulnerable)) continue;
    }
    const fallback = h.id === 'cash' ? ['sellcourse', 'subsidy', ...(G.perf(S) >= ACT.raise.p.失败线 ? ['raise'] : [])] : alternatives[h.id];
    if (act || fallback) {
      act = [act, ...(fallback || [])].find(id => id && ready(id));
      if (!act) continue;
      if (act === 'wash') {
        const p = ACT.wash.p;
        const evidence = washTargets(S, p).find(d => h.id === 'dirt' || DIRT[d.type]?.crime);
        if (!evidence || washFee(S, evidence, p) > S.cash) continue;
      }
      target = 'act:' + act;
      title = actName(S, ACT[act]);
      if (h.id === 'cash') reason = text('focus.cash', { 现金: G.money(S, S.cash), 月数: Math.max(0, G.runway(S)).toFixed(1) });
      if (h.id === 'raise') reason = text('focus.funding', { 业绩: G.perf(S).toFixed(2), 股权: Math.round(S.equity) });
      if (h.id === 'morale') reason = text('focus.morale', { 士气: Math.round(S.morale) });
      if (h.id === 'vam') reason = text('focus.vam', { 月数: S.vam.due - S.t, 现在: G.fmtUsers(S.users + S.fake), 目标: G.fmtUsers(S.vam.target) });
      if (h.id === 'reg') reason = text('focus.reg', { 压力: Math.round(S.reg), 上限: P['reg.max'] });
      if (h.id === 'selfdev') reason = text('focus.selfdev', { 现金: G.money(S, S.cash) });
      if (h.id === 'ipo' && act === 'wash') reason = text('focus.wash', { 张数: S.dirt.length });
      if (h.id === 'ideo-new') reason = text('focus.ideo', { 行动点: S.ap });
    } else {
      if (!target || h.later || (h.go?.ltab && !ltabOpen(S, h.go.ltab)) ||
          (h.go?.rtab && (!rightOpen(S) || !rtabOpen(S, h.go.rtab)))) continue;
      if (target.startsWith('pol:') && !isOpen(S, 'policy')) continue;
      if (h.id === 'hire') {
        const candidate = S.cands.find(c => 'who:' + c.uid === target);
        if (!candidate || S.cash < candidate.salary * G.mod(S, 'salaryMult')) continue;
        target = 'hire:' + candidate.uid;
        title = text('focus.hire', { 姓名: candidate.name });
      } else if (target.startsWith('push:')) {
        const project = S.projects.find(p => 'push:' + p.uid === target);
        title = text('focus.project', { 项目: project.name });
      } else if (target === 'gpu:+') title = text('focus.compute');
      else if (h.id === 'x996') title = text('focus.work');
    }
    if (seen[target]) continue;
    const weight = h.id.startsWith('proj-') ? 'deadlineWeight' : weights[h.id] || 'weight';
    const tier = P['focus.' + h.lv], score = P['focus.' + weight] * G.clamp(urgency(S, h), 0, 1);
    if (!best || tier > best.tier || (tier === best.tier && score > best.score)) {
      best = { id: h.id, lv: h.lv, act, go: act ? { ltab: ACT[act].tab } : h.go, target, tier, score,
        title: S.tut?.on ? text('focus.mentor', { 行动: title }) : title, text: reason };
    }
  }
  return best;
}
