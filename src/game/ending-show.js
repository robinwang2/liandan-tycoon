import { DIRT, ENDINGS, MONTHS, P, STAGES } from '../data/defs.js';
import events from '../data/tables/events.json' with { type: 'json' };
import { english } from '../i18n/index.js';
import { sourceField } from '../i18n/tables.js';
import { fill, text } from '../data/text.js';
import { dateStr, money } from './engine.js';

// This journal belongs to a saved run. Simulation-only snapshots need no presentation data.
export const newRunId = () => crypto.randomUUID?.() ?? Array.from(crypto.getRandomValues(new Uint32Array(4))).join('-');
export function beginEndingJournal(s) {
  s.runId ??= newRunId();
  s.endingJournal ??= { expenses: [], rounds: [], scandals: [] };
}
export function recordEndingChoice(s, dialog, option) {
  if (!s.over || !s.endingJournal || !dialog.id) return;
  const event = events.EVENTS_CORE.find(e => e.id === dialog.id);
  const choice = event?.options.findIndex(o => [sourceField(o, 'label'), english[sourceField(o, 'label')]].includes(option.label)) ?? -1;
  if (choice >= 0) s.endingJournal.trigger = { event: dialog.id, choice };
}
export const endingPhase = s => ENDINGS[s.over.id].seconds && !s.endingComplete ? 'prelude' : 'end';

export function endingCard(s) {
  const e = ENDINGS[s.over.id];
  if (!e.seconds) return null;
  const j = s.endingJournal || {}, curr = n => money(s, n), month = Math.min(s.over.t, MONTHS);
  const trigger = j.trigger && events.EVENTS_CORE.find(row => row.id === j.trigger.event);
  const choice = trigger?.options[j.trigger.choice];
  const history = [], templates = e.historyText.split('\n');
  const bySeverity = rows => rows.slice().sort((a,b) => b.sev - a.sev);
  // For the investigation rank the disclosed and still-open files together,
  // then use the sheet order to distinguish public from internal evidence.
  const caseFiles = s.over.id === 'jail' ? bySeverity([...(j.scandals || []), ...s.dirt]).slice(0,e.historyLimit) : null;
  const dirtRow = d => ({ 日期: dateStr(d.t), 黑料: DIRT[d.type]?.name || d.type, 严重度: Math.round(d.sev) });
  const rounds = (j.rounds || []).slice().reverse();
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
  };
  e.historyOrder.split(' ').forEach((key,i) => {
    for (const vars of candidates[key]().slice(0,e.historyLimit-history.length)) history.push(fill(templates[i],vars));
  });
  return { title: e.title, intro: fill(e.intro,{ 现金: curr(s.cash), 估值: curr(s.over.val), 月数: month,
    门槛: curr(P['end.giant']), 股权: Math.round(s.equity), 涉罪: Math.round(s.exposedCrime) }),
    choice: choice ? trigger.title+' · '+choice.label : '', history };
}
