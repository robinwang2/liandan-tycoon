// 新手教学：系统逐个开放，每开放一样就由「学长老周」讲两句。
// 一课 = 老周讲一句 → 玩家动手（did 里的任一操作）→ 结果卡摆出数值前后对比和老周的点评（tut.<步骤>.after）→ 下一课。
// 状态存在 S.tut = { on, open: { key: 1 }, queue: [key...], dirt0 }；S.tut 为空表示老手模式，全部开放。
// 老周说的话在 文本.xlsx「教学」里（tut.<步骤>.title / .text）；每一步第几个月开放在 平衡参数.xlsx 里（tut. 开头）。
import { runway } from '../game/engine.js';
import { ACT } from '../game/actions.js';
import { P } from '../data/defs.js';
import { text, hasText } from '../data/text.js';

// did 是做了就算学会的操作（data-a 的值，写到冒号为止算前缀）。hl 以冒号结尾 = 第一个能点的同类按钮。
// 按顺序检查；when 满足就开放。hl 是要高亮的按钮（data-a 的值），go 是顺手切过去的页签；tip 返回这一步用「教学」表里的哪一段（默认 tut.<key>）
export const STEPS = [
  { key: 'start', when: () => true, hl: 'act:code', did: ['act:code'] },
  // 写完代码紧接着教造势：同一个月里就能看到「下月新增用户」明显变多
  { key: 'pr', when: S => (S.tut.open.start && !S.tut.queue.includes('start')) || S.t >= P['tut.pr'], hl: 'act:hype', go: { ltab: 'pr' }, did: ['act:hype', 'act:ads', 'act:goodpr'] },
  { key: 'team', when: S => S.t >= P['tut.team'], hl: 'hire:', go: { ltab: 'team', rtab: 'team' }, did: ['hire:'] },
  { key: 'product', when: S => S.t >= P['tut.product'], hl: 'act:sprint', go: { ltab: 'rd', rtab: 'fin' }, did: ['act:sprint'] },
  { key: 'model', when: S => S.t >= P['tut.model'], tip: S => (S.ownModel ? 'tut.model' : 'tut.model.app'), hl: S => (S.ownModel ? 'gpu:+' : null), go: { ltab: 'ops', rtab: 'board' }, did: ['gpu:'] },
  { key: 'cap', when: S => S.t >= P['tut.cap'] || runway(S) < P['tut.capRunway'], hl: 'ltab:cap', go: { ltab: 'cap' }, did: ['act:raise'] },
  { key: 'dirt', when: S => S.t >= P['tut.dirt'] || S.exposed > 0 || S.dirt.length > (S.tut.dirt0 || 0), go: { rtab: 'safe' } },
  { key: 'policy', when: S => S.t >= P['tut.policy'], hl: 'ltab:ops', go: { ltab: 'ops' }, did: ['pol:'] },
  { key: 'chain', when: S => S.projects.length > 0 || Object.keys(S.chains).length > 0, go: { rtab: 'chain' } },
  { key: 'perks', when: S => S.perks.length > 0, go: { rtab: 'perks' } },
  { key: 'done', when: S => S.t >= P['tut.done'] && S.tut.open.policy },
];
const STEP = Object.fromEntries(STEPS.map(s => [s.key, s]));

export { isOpen, actOpen, ltabOpen, rtabOpen, gaugeOpen, chipOpen, rightOpen } from '../game/tutorial-access.js';

// 检查有没有新开放的系统；有就排进教学队列。返回是否有变化
export function advanceTutorial(S) {
  const T = S.tut;
  if (!T?.on) return false;
  let changed = false;
  for (const s of STEPS) if (!T.open.done && !T.open[s.key] && s.when(S)) { T.open[s.key] = 1; T.queue.push(s.key); changed = true; }
  if (T.open.done && !T.queue.length) T.on = false;            // 教学结束：之后全部开放
  return changed;
}
export function currentTip(S) {
  const key = S.tut?.queue?.[0];
  if (!key) return null;
  const s = STEP[key], k = s.tip ? s.tip(S) : 'tut.' + key, bay = S.co?.region === 'bay';
  const hl = typeof s.hl === 'function' ? s.hl(S) : s.hl;
  const vars = { 流血线: ACT.raise.p.流血线, 监管线: P['reg.high'] };            // 正文里提到的线，和规则读同一个数
  return { key, title: text(k + '.title', vars, bay), text: text(k + '.text', vars, bay), ...(hl ? { hl } : {}), ...(s.go ? { go: s.go } : {}) };
}
// 玩家做完一件事：正好是排着队的某一课教的，就算学会，返回这一课的键（结果卡用它取老周的点评）
export function learn(S, target) {
  const at = S.tut?.on ? S.tut.queue.findIndex(key => STEP[key].did?.some(d => (d.endsWith(':') ? target.startsWith(d) : target === d))) : -1;
  return at < 0 ? null : S.tut.queue.splice(at, 1)[0];                       // 还没讲到就自己会了的，也不再讲
}
export const afterText = (S, key) => (key && hasText(`tut.${key}.after`) ? text(`tut.${key}.after`, null, S.co?.region === 'bay') : '');
export function dismissTip(S) {
  const T = S.tut;
  if (!T?.queue?.length) return;
  if (T.queue.shift() === 'done') T.queue.length = 0;
  if (T.open.done && !T.queue.length) T.on = false;
}
