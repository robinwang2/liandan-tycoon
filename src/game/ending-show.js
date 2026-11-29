import { AGI_CAP, DIRT, ENDINGS, MONTHS, P, POLICIES, STAGES } from '../data/defs.js';
import events from '../data/tables/events.json' with { type: 'json' };
import chains from '../data/tables/chains.json' with { type: 'json' };
import { playerModel, playerName } from '../data/player-names.js';
import { english } from '../i18n/index.js';
import { sourceField } from '../i18n/tables.js';
import { fill, text } from '../data/text.js';
import { dateStr, money, rivalName, rivalOf } from './engine.js';
import { OPT_INDEX } from './scripted.js';

const findEvent = id => events.EVENTS_CORE.find(e => e.id === id)
  || events.EVENTS_PACK.find(e => e.id === id)
  || chains.EVENTS_CHAINS.find(e => e.id === id);

// This journal belongs to a saved run. Simulation-only snapshots need no presentation data.
export const newRunId = () => crypto.randomUUID?.() ?? Array.from(crypto.getRandomValues(new Uint32Array(4))).join('-');
export function beginEndingJournal(s) {
  s.runId ??= newRunId();
  s.endingJournal ??= { expenses: [], rounds: [], scandals: [], releases: [], safety: { strict: 0, std: 0, loose: 0 } };
  s.endingJournal.releases ??= [];
  s.endingJournal.safety ??= { strict: 0, std: 0, loose: 0 };
}
export function recordEndingChoice(s, dialog, option) {
  if (!s.over || !s.endingJournal || !dialog.id) return;
  const event = findEvent(dialog.id);
  const direct = option?.[OPT_INDEX];
  const choice = direct != null && direct >= 0 && direct < (event?.options?.length ?? 0)
    ? direct
    : event?.options?.findIndex(o => [sourceField(o, 'label'), english[sourceField(o, 'label')]].includes(option.label)) ?? -1;
  if (choice >= 0) s.endingJournal.trigger = { event: dialog.id, choice };
}
export const endingPhase = s => ENDINGS[s.over.id].seconds && !s.endingComplete ? 'prelude' : 'end';

export function endingCard(s) {
  const e = ENDINGS[s.over.id];
  if (!e.seconds) return null;
  const j = s.endingJournal || {}, curr = n => money(s, n), month = Math.min(s.over.t, MONTHS);
  const trigger = j.trigger && findEvent(j.trigger.event);
  const choice = trigger?.options?.[j.trigger.choice];
  const history = [], templates = e.historyText.split('\n');
  const bySeverity = rows => rows.slice().sort((a,b) => b.sev - a.sev);
  // For the investigation rank the disclosed and still-open files together,
  // then use the sheet order to distinguish public from internal evidence.
  const caseFiles = s.over.id === 'jail' ? bySeverity([...(j.scandals || []), ...s.dirt]).slice(0,e.historyLimit) : null;
  const dirtRow = d => ({ 日期: dateStr(d.t), 黑料: DIRT[d.type]?.name || d.type, 严重度: Math.round(d.sev) });
  const rounds = (j.rounds || []).slice().reverse();
  const releases = j.releases || [];
  const agiRel = releases.slice().reverse().find(r => r.cap >= AGI_CAP) || releases.at(-1)
    || (s.model ? { t: Math.max(1, s.lastReleaseT > 0 ? s.lastReleaseT : month), ver: s.model.ver, cap: s.model.cap, bench: s.model.bench } : null);
  const relModel = agiRel ? `${playerName(s, 'modelName')}-${agiRel.ver}` : playerModel(s);
  const safety = j.safety || {}, strictMonths = safety.strict || 0;
  const safetyTotal = strictMonths + (safety.std || 0) + (safety.loose || 0);
  const safetyTier = POLICIES.safety.opts[s.policies.safety]?.name || s.policies.safety;
  const deal = j.deal || null;
  const dealPay = deal?.pay ?? s.over.pay ?? 0;
  const dealOffer = deal?.offer ?? (s.equity > 0 && dealPay > 0 ? dealPay / (s.equity / 100) : s.over.val);
  const isProbe = j.trigger?.event === 'probe';
  // Hist index zero is the first completed month. Rank by the change in slope,
  // then show the selected inflections in calendar order.
  const curve = s.hist.map((h,i,a) => {
    const before = a[i-1]?.[2] ?? h[2], prior = a[i-2]?.[2] ?? before;
    return { t: i+1, before, val: h[2], bend: Math.abs(h[2]-2*before+prior) };
  });
  const candidates = {
    expense: () => (j.expenses?.length ? j.expenses : [ { t: Math.max(1,s.t-1), cs: s.last.cs || {} } ])
      .flatMap(({t,cs}) => Object.entries(cs).filter(([k,v]) => k !== 'total' && v > 0).map(([kind,value]) => ({t,kind,value})))
      .sort((a,b) => b.value-a.value).map(x => ({ 日期: dateStr(x.t), 项目: text('ui.fin.'+(x.kind === 'api'?'upstream':x.kind)), 金额: curr(x.value) })),
    balance: () => history.length ? [] : [{ 日期: dateStr(month), 金额: curr(s.cash) }],
    round: () => rounds.map(x => ({ 日期: dateStr(x.t), 轮次: STAGES[x.stage].name, 金额: curr(x.val) })),
    profit: () => [{ 月数: s.streak.profit }],
    scandal: () => bySeverity(j.scandals || []).filter(x => !caseFiles || caseFiles.includes(x)).map(dirtRow),
    pending: () => bySeverity(s.dirt).filter(x => !caseFiles || caseFiles.includes(x)).map(dirtRow),
    exposure: () => history.length ? [] : [{ 曝光: Math.round(s.exposed) }],
    dilution: () => rounds.map(x => ({ 日期: dateStr(x.t), 轮次: STAGES[x.stage].name, 股权: Math.round(x.equity) })),
    stake: () => history.length ? [] : [{ 士气: Math.round(s.morale) }],
    pivot: () => curve.filter(x => x.t > 1).sort((a,b) => b.bend-a.bend).slice(0,e.historyLimit)
      .sort((a,b) => a.t-b.t).map(x => ({ 日期: dateStr(x.t), 前值: curr(x.before), 金额: curr(x.val) })),
    release: () => agiRel ? [{ 日期: dateStr(agiRel.t), 模型: relModel, 能力: agiRel.cap.toFixed(1), 跑分: agiRel.bench.toFixed(1) }] : [],
    safety: () => safetyTotal > 0 ? [{ 占比: Math.round(strictMonths / safetyTotal * 100), 严审月数: strictMonths, 总月数: safetyTotal, 安全档位: safetyTier }] : [],
    safetyNow: () => safetyTotal > 0 ? [] : [{ 安全档位: safetyTier }],
    sandbox: () => s.flags?.aligned ? [{}] : [],
    cluster: () => [{ 显卡: Math.round(s.gpu), 月数: s.furnace?.months || 0 }],
    deal: () => {
      const r = deal?.rival && rivalOf(s, deal.rival);
      const rival = r ? rivalName(r) : text('fmt.rival', null, s.co.region === 'bay');
      const boss = r ? rivalName(r, 'boss') : text('fmt.boss', null, s.co.region === 'bay');
      return [{ 日期: dateStr(deal?.t ?? month), 对手: rival, 老板: boss, 报价: curr(dealOffer) }];
    },
    dealStake: () => rounds.length ? [] : [{ 估值: curr(s.over.val), 股权: Math.round(deal?.equity ?? s.equity), 到手: curr(dealPay) }],
    flight: () => isProbe ? [{ 日期: dateStr(month), 涉罪: Math.round(s.exposedCrime) }] : [],
    poachDeal: () => isProbe ? [] : [{ 日期: dateStr(month), 估值: curr(s.over.val) }],
    teamLeft: () => [{ 人数: s.staff.length, 士气: Math.round(s.morale) }],
    flightScandal: () => isProbe ? bySeverity(j.scandals || []).slice(0, 1).map(dirtRow) : [],
    cashLeft: () => history.length < e.historyLimit ? [{ 日期: dateStr(month), 金额: curr(s.cash) }] : [],
  };
  e.historyOrder.split(' ').forEach((key,i) => {
    for (const vars of candidates[key]().slice(0,e.historyLimit-history.length)) history.push(fill(templates[i],vars));
  });
  return { title: e.title, intro: fill(e.intro,{ 现金: curr(s.cash), 估值: curr(s.over.val), 月数: month,
    门槛: curr(P['end.giant']), 股权: Math.round(s.equity), 涉罪: Math.round(s.exposedCrime),
    日期: dateStr(month), 模型: relModel, 跑分: agiRel ? agiRel.bench.toFixed(1) : '0.0',
    能力: agiRel ? agiRel.cap.toFixed(1) : '0.0', 阈值: AGI_CAP, 报价: curr(dealOffer), 到手: curr(dealPay) }),
    choice: choice ? trigger.title+' · '+choice.label : '', history };
}
