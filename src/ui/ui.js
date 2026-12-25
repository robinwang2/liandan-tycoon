import { richMarks } from './rich.js';
import { getLang, setLang, onLanguage, tr } from '../i18n/index.js';
import './ending-show.css';
import { beginEndingJournal, endingCard, endingPhase } from '../game/ending-show.js';
import { slotMenu } from './save-slots.js';
import './save-slots.css';
import { historyText } from '../i18n/history-text.js';
import { unmark } from '../game/save-slots.js';
import { dialogView, restoreDialog } from './dialog-view.js';
// 《大模型大亨》界面层：DOM 浮层，负责渲染、接收点击、调度引擎和 3D 场景。
import * as G from '../game/engine.js';
import { diplomaticMenu, diplomacyLines, executeDiplomacy, dipText, describe, treatyDurations, treatyOptions, diplomacyRule, diplomacyOverview, diplomacyGraph, diplomacyTargetState, diplomacyBottomData } from '../game/diplomacy.js';
import { rivalCeoView, rivalLogText } from '../game/rival-ceo.js';
import * as A from '../game/actions.js';
import './monthly-focus.css';
import { finishFocus } from '../game/monthly-focus.js';
import { monthlyFocus } from '../game/advice.js';
import { AGI_CAP, ATTRS, REGIONS, ROUTES, TRACKS, TRAITS, TRAIT, OUTFITS, officeName, ROLES, STAFF_QUIRKS, POLICIES, PERK, FEAT, STAGES, DATA_SOURCES, DIRT, ENDINGS, ACHIEVEMENTS, META_SHOP, CAT, MONTHS, MOD_NAME, KIND_NAME, floorsOf, DEPTS, IDEO_FLAG_MODS, P } from '../data/defs.js';
import { CHAINS } from '../data/events_chains.js';
import * as IDEO from '../game/ideology.js';
import { LOGOS, BRAND_COLORS, logoSVG, logoDataURL } from './logos.js';
import { artURL, ENDING_ART } from './art.js';
import { avatarSVG } from './avatar.js';
import { look, nextRows, statRows, people, preview } from './impact.js';
import { advanceTutorial, currentTip, dismissTip, learn, afterText, isOpen, actOpen, ltabOpen, rtabOpen, gaugeOpen, chipOpen, rightOpen } from './tutorial.js';
import { icon } from './icons.js';
import { playThemeFx, stopThemeFx } from './themefx.js';
import { createAudio } from '../audio/audio.js';
import { text, fill, TEXT } from '../data/text.js';
import { nameBits, namePool, defaultName, displayName, playerName, playerModel } from '../data/player-names.js';

const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const nl = s => esc(s).replace(/\n/g, '<br>');
// 界面上的字在 文本.xlsx「界面」里（意识形态页的两地说法在「路线之争」里）。
// ut = 纯文字（后面还会再转义的地方用）；uh = 直接拼进 HTML 的：表里的字先转义，{变量} 原样放进去（变量可能是代码拼好的 HTML）
const bayUI = () => (S ? S.co.region === 'bay' : V.W?.region === 'bay');
const pickText = (key, bay) => { const e = TEXT[key]; if (!e) throw new Error(`tables/文本.xlsx 里没有「${key}」`); return bay && e.bay != null ? e.bay : e.text; };
const ut = (key, vars) => text(key, vars, bayUI());
const uh = (key, vars, bay = bayUI()) => fill(esc(pickText(key, bay)), vars);
const ivh = (key, vars, us = IDEO.verOf(S) === 'us') => fill(esc(pickText(key, us)), vars);   // 路线之争：按版本挑说法
const lines = (key, bay) => pickText(key, bay).split('\n').map(s => s.trim()).filter(Boolean);
const pct = (a, b) => (b > 0 ? Math.min(100, a / b * 100) : 0);
const rnd = arr => arr[Math.floor(Math.random() * arr.length)];

let S = null, meta = G.loadMeta(), office = null, ui = null, toastTimer = 0, flashTimer = 0, scaleTimer = 0, lastEl = null;
const V = { screen: 'title', ltab: 'rd', rtab: 'board', dlg: null, res: null, toast: null, W: null, summary: null, wait: false, hints: [], recActs: new Set(), hintSeen: {} };

// 音频：WebAudio 现场合成的音效 + 环境声 + 生成式配乐（src/audio/audio.js），不依赖任何音频文件
const audio = createAudio();
let muted = false;
try { muted = localStorage.getItem('ldt_mute') === '1'; const v = JSON.parse(localStorage.getItem('ldt_audio_v1') || 'null'); if (v) audio.setVolume(v); } catch { /* 读不到就用默认 */ }
audio.setMuted(muted);
const sfx = (kind, o) => audio.sfx(kind, o);
function setMuted(m) { muted = m; audio.setMuted(m); try { localStorage.setItem('ldt_mute', m ? '1' : '0'); } catch { /* 存不了就算了 */ } }
const FX_SOUND = { money: 'coin', confetti: 'confetti', levelup: 'levelup', alarm: 'alarm', boom: 'boom', cameo: 'cameo', release: 'release' };
const onRackImpact = () => sfx('stamp');
const reducedMotion = globalThis.matchMedia?.('(prefers-reduced-motion: reduce)');
let sceneSession = 0, previewRacks = null;
const CLICK_SND = { ltab: 'tab', rtab: 'tab', dlg: 'choose', next: null, floor: null };
// 界面框架里的图标（事件、卡牌等内容里的 emoji 保留）
const TAB_IC = { rd: 'flask', team: 'people', cap: 'coins', pr: 'megaphone', ops: 'gear', ideo: 'flag' };
// 事件链登记表：普通链 + 路线之争和它解锁的两条链
const CHAIN_INFO = { ...CHAINS, ...IDEO.IDEO_CHAIN_INFO };
const chainInfo = id => (id === 'ideo' ? { title: text('ideo.page.chain'), icon: text('ideo.page.chainIcon', null, !!S && IDEO.verOf(S) === 'us') } : CHAIN_INFO[id]);
const ACT_IC = { code: 'code', release: 'rocket', furnace: 'swap', selfdev: 'target', sprint: 'puzzle', paper: 'paper', headhunt: 'search_user', teambuild: 'party', pie: 'cake', office: 'building', raise: 'handshake', roadshow: 'mic', ipo: 'bell', sellcourse: 'book', subsidy: 'gift', lobby: 'capitol', hype: 'megaphone_loud', ads: 'ad', goodpr: 'heart', navy: 'ghost', fakeusers: 'mask', wash: 'washer', digdirt: 'shovel', beg: 'hand', sweep: 'broom', agi: 'sparkles', mobilize: 'megaphone_loud', utopia: 'sun', selfcrit: 'eye', subbotnik: 'broom', plan: 'calendar', yank: 'target', bci: 'bolt', buyback: 'swap', costcut: 'minus', spinoff: 'rocket' };

// 建角向导里「🎲 随机」用的名字（一行一个）
const wizardName = (wizard, field) => displayName(field, wizard[field], wizard.region, wizard.autoNames);
function rollName(wizard, field) {
  wizard[field] = rnd(namePool(field, wizard.region));
  wizard.autoNames |= nameBits[field];
}
const TITLE_STAFF = ['res', 'eng', 'eng', 'ops', 'biz', 'legal', 'res'].map((role, i) => ({ id: 't' + i, role, mood: 60 + i * 5 }));
const visualAudit = Boolean(import.meta.env?.DEV && typeof location !== 'undefined' && new URLSearchParams(location.search).has('visual-audit'));
const brandLogo = (co, size) => (co?.logo ? logoSVG(co.logo, co.brand, size) : '🖥️');

// ───────── 标题 / 建角 / 局外 ─────────
const langButton = () => `<button class="btn lang-toggle" data-a="lang" aria-label="${getLang() === 'en' ? '切换到中文' : 'Switch to English'}">${getLang() === 'en' ? '中' : 'EN'}</button>`;
function title() {
  const auto = G.inspectSlot(0), save = G.openSlot(auto);
  return `<section class="title"><h1>${uh('ui.title.name')}</h1>${text('ui.title.sub') ? `<p class="sub">${uh('ui.title.sub')}</p>` : ''}
  <div class="tbtns"><button class="btn big go" data-a="new">${uh('ui.title.new')}</button>
  ${save ? `<button class="btn big" data-a="continue">${uh('ui.title.continue')}<small>${esc(playerName(save, 'coName'))} · ${G.dateStr(save.t)}</small></button>` : ''}
  ${!save && auto.status !== 'empty' ? '<small>'+uh('slots.'+auto.status)+'</small>' : ''}
  <button class="btn" data-a="slots">${uh('slots.title')}</button>${langButton()}<button class="btn" data-a="meta">${uh('ui.title.meta')}<small>${uh('ui.points', { 点数: meta.points })}</small></button><button class="btn" data-a="settings">${icon('settings', 18)}${uh('ui.title.settings')}</button></div>
  ${!visualAudit && office?.quality?.()?.igpu ? `<p class="gpu-tip">${uh('ui.title.igpu', { 显卡: esc(office.quality().gpu), 建议: uh('ui.gpuTip') })}</p>` : ''}
  <p class="fine">${uh('ui.title.fine')}<br>${uh('ui.title.record', { 次数: meta.runs, 最高分: meta.best })}</p></section>`;
}
const firstOf = (group, region) => TRAITS[group].find(t => !t.region || t.region === region).id;
function newWizard() {
  const region = 'bay', attrs = Object.fromEntries(ATTRS.map(a => [a.id, P['start.attrBase']]));
  const wizard = {
    step: 0, autoNames: 0, region, attrs, pts: P['start.attrPoints'] + (meta.own.m_point ? P['meta.attrPoint'] : 0) + (meta.own.m_point2 ? P['meta.attrPoint'] : 0),
    edu: 'yao', bg: 'bigtech', quirk: 'none', motto: 'm_allin', outfit: 'turtleneck', route: 'model', track: 'chat',
    cofounder: 'c_solo', seed: 's_self', district: firstOf('district', region), mission: 'v_agi', logo: LOGOS[region][0].id, brand: BRAND_COLORS[0],
    tutorial: meta.runs === 0,                                               // 第一次玩默认开新手教学
  };
  for (const field of Object.keys(nameBits)) rollName(wizard, field);
  return wizard;
}
const ptsLeft = W => W.pts - ATTRS.reduce((a, x) => a + W.attrs[x.id] - P['start.attrBase'], 0);
const wizTraits = W => [W.edu, W.bg, W.quirk, W.motto, W.cofounder, W.seed, W.district, W.mission];
function startPreview(W) {                                            // 和引擎的结算顺序保持一致
  let cash = REGIONS[W.region].cash, eq = 100;
  for (const id of wizTraits(W)) { const st = TRAIT[id]?.start; if (!st) continue; cash += st.cash || 0; cash *= st.cashMult || 1; eq += st.equity || 0; }
  return { cash: cash + (meta.own.m_cash ? P['meta.cash'] : 0), eq };
}
function wizard() {
  const W = V.W, steps = lines('ui.wiz.steps'), R = REGIONS[W.region];
  const grp = (k, t, cls = 'cards3') => `<h2>${t}</h2><div class="${cls}">${TRAITS[k].filter(x => !x.region || x.region === W.region).map(x => {
    const lock = G.traitLocked(meta, x);
    return `<button class="pick sm ${W[k] === x.id ? 'on' : ''} ${lock ? 'lock' : ''}" data-a="w:pick:${k}:${x.id}" ${lock ? 'disabled' : ''}><span class="pi">${lock ? '🔒' : x.icon}</span><b>${x.name}</b><small>${lock ? uh('ui.wiz.locked', { 点数: x.cost }) : x.desc}</small></button>`;
  }).join('')}</div>`;
  let body = '';
  if (W.step === 0) {
    body = `<h2>${uh('ui.wiz.name.h')}</h2><div class="form"><label>${uh('ui.wiz.name.label')}<input data-f="name" maxlength="12" value="${esc(wizardName(W, 'name'))}"></label><button class="btn sm" data-a="w:rand">${uh('ui.wiz.rand')}</button></div>
    <h2>${uh('ui.wiz.region.h')}</h2><div class="cards2">${Object.values(REGIONS).map(r => `<button class="pick ${W.region === r.id ? 'on' : ''}" data-a="w:region:${r.id}"><span class="pi">${r.icon}</span><b>${r.name}</b><em>${r.tagline}</em><ul>${r.desc.map(d => `<li>${d}</li>`).join('')}</ul><small>${uh('ui.wiz.region.cash', { 币: r.cur, 金额: r.cash })}</small></button>`).join('')}</div>
    <h2>${uh('ui.wiz.outfit.h')}</h2><div class="cards4">${OUTFITS.map(o => `<button class="pick sm ${W.outfit === o.id ? 'on' : ''}" data-a="w:pick:outfit:${o.id}"><span class="pi">${o.icon}</span><b>${o.name}</b><small>${o.desc}</small></button>`).join('')}</div>
    ${grp('motto', uh('ui.wiz.motto.h'))}`;
  } else if (W.step === 1) {
    const left = ptsLeft(W);
    body = `<h2>${uh('ui.wiz.attr.h')}<small>${uh('ui.wiz.attr.left', { 点数: `<b class="pts">${left}</b>`, 起步: P['start.attrBase'], 最高: P['start.attrMax'] })}</small></h2>${ATTRS.map(a => `<div class="attr"><span class="ai">${a.icon}</span><div><b>${a.name}</b><small>${a.desc}</small></div><div class="stepper"><button class="btn sm" data-a="w:attr:${a.id}:-1" ${W.attrs[a.id] <= P['start.attrBase'] ? 'disabled' : ''}>−</button><b>${W.attrs[a.id]}</b><button class="btn sm" data-a="w:attr:${a.id}:1" ${left <= 0 || W.attrs[a.id] >= P['start.attrMax'] ? 'disabled' : ''}>＋</button></div><div class="pips">${'<i class="on"></i>'.repeat(W.attrs[a.id])}${'<i></i>'.repeat(P['start.attrMax'] - W.attrs[a.id])}</div></div>`).join('')}`;
  } else if (W.step === 2) {
    body = grp('edu', uh('ui.wiz.edu.h')) + grp('bg', uh('ui.wiz.bg.h')) + grp('quirk', uh('ui.wiz.quirk.h'));
  } else if (W.step === 3) {
    body = `<h2>${uh('ui.wiz.route.h')}</h2><div class="cards2">${Object.values(ROUTES).map(r => `<button class="pick ${W.route === r.id ? 'on' : ''}" data-a="w:pick:route:${r.id}"><span class="pi">${r.icon}</span><b>${r.name}</b><em>${r.sub}</em><ul>${r.desc.map(d => `<li>${d}</li>`).join('')}</ul></button>`).join('')}</div>
    <h2>${uh('ui.wiz.track.h')}</h2><div class="cards4">${Object.values(TRACKS).map(t => `<button class="pick sm ${W.track === t.id ? 'on' : ''}" data-a="w:pick:track:${t.id}"><span class="pi">${t.icon}</span><b>${t.name}</b><small>${t.desc}</small></button>`).join('')}</div>
    ${grp('cofounder', uh('ui.wiz.cofounder.h'))}${grp('seed', uh('ui.wiz.seed.h'))}${grp('district', uh('ui.wiz.district.h'))}`;
  } else {
    const pv = startPreview(W), ms = TRAIT[W.mission];
    body = `<h2>${uh('ui.wiz.co.h')}</h2><div class="form"><label>${uh('ui.wiz.co.label')}<input data-f="coName" maxlength="10" value="${esc(wizardName(W, 'coName'))}"></label><label>${uh('ui.wiz.model.label')}<input data-f="modelName" maxlength="8" value="${esc(wizardName(W, 'modelName'))}"></label><button class="btn sm" data-a="w:randco">${uh('ui.wiz.rand')}</button></div>
    <h2>${uh('ui.wiz.logo.h')}<small>${uh('ui.wiz.logo.tip', null, W.region === 'bay')}</small></h2>
    <div class="logos">${LOGOS[W.region].map(l => `<button class="lgp ${W.logo === l.id ? 'on' : ''}" data-a="w:pick:logo:${l.id}">${logoSVG(l.id, W.brand, 50)}<b>${l.name}</b><small>${l.desc}</small></button>`).join('')}</div>
    <h2>${uh('ui.wiz.brand.h')}</h2><div class="swatches">${BRAND_COLORS.map(c => `<button class="sw ${W.brand === c ? 'on' : ''}" style="--c:${c}" data-a="w:brand:${c}" aria-label="${uh('ui.wiz.brand.aria', { 颜色: c })}"></button>`).join('')}</div>
    ${grp('mission', uh('ui.wiz.mission.h'), 'cards2')}
    <div class="brandcard">${logoSVG(W.logo, W.brand, 64)}<div><h3 data-live="co">${esc(wizardName(W, 'coName'))}</h3><p>${ms.name}</p></div><div class="nums"><small>${uh('ui.wiz.card.cash')}</small><b>${uh('ui.wiz.card.cashValue', { 币: R.cur, 金额: Math.round(pv.cash) })}</b><small>${uh('ui.wiz.card.equity', { 股权: pv.eq })}</small></div></div>
    <label class="chkline"><input type="checkbox" data-f="tutorial" ${W.tutorial ? 'checked' : ''}> <b>${uh('ui.wiz.tutorial')}</b>${uh('ui.wiz.tutorial.desc')}</label>`;
  }
  return `<section class="wizard panel"><div class="wsteps">${steps.map((s, i) => `<span class="${i === W.step ? 'on' : i < W.step ? 'done' : ''}">${i + 1}. ${s}</span>`).join('')}</div><div class="wbody scroll" data-sc="w${W.step}">${body}</div>
  <div class="wfoot">${langButton()}<button class="btn ghost" data-a="${W.step ? 'w:step:-1' : 'back'}">${W.step ? uh('ui.wiz.prev') : uh('ui.back')}</button>${W.step === 1 && ptsLeft(W) > 0 ? `<small>${uh('ui.wiz.unspent', { 点数: ptsLeft(W) })}</small>` : ''}${W.step < 4 ? `<button class="btn big" data-a="w:step:1">${uh('ui.wiz.next')}</button>` : `<button class="btn big go" data-a="w:start">${uh('ui.wiz.start')}</button>`}</div></section>`;
}
function metaScreen() {
  return `<section class="wizard panel"><div class="wsteps"><span class="on">${uh('ui.meta.h')}</span><b class="mp">${uh('ui.points', { 点数: meta.points })}</b></div><div class="wbody scroll" data-sc="m">
  <h2>${uh('ui.meta.shop')}<small>${uh('ui.meta.shop.tip')}</small></h2><div class="shop">${META_SHOP.map(it => { const own = meta.own[it.id], lock = it.need && !meta.own[it.need]; return `<button class="pick sm ${own ? 'on' : ''}" data-a="buy:${it.id}" ${own || lock || meta.points < it.cost ? 'disabled' : ''}><b>${it.name}</b><small>${own ? uh('ui.meta.owned') : lock ? uh('ui.meta.needPrev') : uh('ui.meta.cost', { 点数: it.cost })}</small></button>`; }).join('')}</div>
  <h2>${uh('ui.meta.ends')}<small>${Object.keys(meta.ends).length}/${Object.keys(ENDINGS).length}</small></h2><div class="gal">${Object.entries(ENDINGS).map(([id, e]) => (meta.ends[id] ? `<span class="got" title="${uh('ui.meta.endCount', { 次数: meta.ends[id] })}">${e.icon} ${e.name}</span>` : `<span>${uh('ui.meta.unknown')}</span>`)).join('')}</div>
  <h2>${uh('ui.meta.ach')}<small>${Object.keys(meta.ach).length}/${Object.keys(ACHIEVEMENTS).length}</small></h2><div class="gal">${Object.entries(ACHIEVEMENTS).map(([id, a]) => `<span class="${meta.ach[id] ? 'got' : ''}" title="${esc(a.desc)}">${meta.ach[id] ? a.icon : '🔒'} ${a.name}</span>`).join('')}</div>
  </div><div class="wfoot">${langButton()}<button class="btn ghost" data-a="back">${uh('ui.back')}</button></div></section>`;
}

// ───────── 经营主界面 ─────────
const chip = (ic, label, val, sub, cls = '', k = '') => `<div class="chip ${cls}" data-k="${k}"><span class="ci">${ic}</span><div><b><label>${label}</label>${val}</b><small>${sub}</small></div></div>`;
function personPicture(id,role,size,style='avatar') {
  const image=office?.portrait?.(id,role);
  return image ? `<img class="${style}" width="${size}" height="${size}" src="${image}" alt="">` : avatarSVG(id,role,size);
}
const skillDots = n => `<span class="dots">${'<i class="on"></i>'.repeat(n)}${'<i></i>'.repeat(10 - n)}</span>`;
function topbar() {
  const net = G.revenue(S).total - G.costs(S).total, rw = G.runway(S), apm = Math.max(G.apMax(S), S.ap);
  return `<header class="top panel"><div class="brand"><span class="logo" data-a="menu" title="${uh('ui.top.menu')}">${brandLogo(S.co, 36)}</span><div><b>${esc(playerName(S, 'coName'))}</b><span class="stage">${STAGES[S.stage].name}</span><br><small>${uh('ui.top.when', { 日期: G.dateStr(Math.min(S.t, MONTHS)), 月: Math.min(S.t, MONTHS), 总: MONTHS, 地区: REGIONS[S.co.region].name, 办公室: (getLang() === 'en' ? ' · ' : '') + officeName(S) })}</small></div></div>
  <div class="chips">${chip(icon('cash', 20), uh('ui.top.cash'), G.money(S, S.cash), uh('ui.top.net', { 净: G.money(S, net, true), 续航: rw >= 99 ? uh('ui.top.profit') : uh('ui.top.runway', { 月数: rw < 1 ? uh('ui.top.runway.lt1') : Math.floor(rw) }) }), net < 0 && rw < P['advice.cash.runway'] ? 'bad' : net >= 0 ? 'good' : '', 'cash')}
  ${chipOpen(S, 'val') ? chip(icon('valuation', 20), uh('ui.top.val'), G.money(S, G.valuation(S)), uh('ui.top.perf', { 业绩: G.perf(S).toFixed(2) }), '', 'val') : ''}
  ${!chipOpen(S, 'users') ? '' : chip(icon('users', 20), uh('ui.top.users'), G.fmtUsers(S.users + S.fake), S.fake > 0.5 ? uh('ui.top.fake', { 假用户: G.fmtUsers(S.fake) }) : uh('ui.top.share', { 份额: (S.users / G.market(S) * 100).toFixed(1) }), '', 'users')}
  ${!chipOpen(S, 'rank') ? '' : S.model ? chip(icon('trophy', 20), uh('ui.top.rank'), uh('ui.top.rankN', { 名次: G.rank(S) }), uh('ui.top.bench', { 模型: esc(playerModel(S)), 跑分: S.model.bench.toFixed(1) }), '', 'bench') : chip(icon('flask', 20), uh('ui.top.model'), uh('ui.top.wrapper'), uh('ui.top.api', { 上游: esc(G.rivalName(G.rivalOf(S, S.upstream))) }))}
  ${!chipOpen(S, 'equity') ? '' : chip(icon('pie', 20), uh('ui.top.equity'), S.equity.toFixed(0) + '%', S.equity < P['coup.equity'] ? uh('ui.top.equity.warn') : uh('ui.top.equity.ok'), S.equity < P['ui.equityBad'] ? 'bad' : '', 'equity')}</div>
  <div class="turn">${langButton()}<div class="ap" title="${uh('ui.top.ap')}">${'<i class="on"></i>'.repeat(Math.max(0, S.ap))}${'<i></i>'.repeat(Math.max(0, apm - S.ap))}</div><button class="btn icon" data-a="settings" title="${uh('ui.title.settings')}">${icon('settings', 18)}</button><button class="btn big next" data-a="next">${uh('ui.top.next')} ${icon('next', 18)}</button></div></header>`;
}
function actCard(a) {
  const st = A.actionState(S, a), rec = !st.why && V.recActs.has(a.id);                     // rec：顶部提示里建议现在做的
  return `<button class="act ${st.why ? 'off' : ''} ${a.shady ? 'shady' : ''} ${rec ? 'rec' : ''}" data-a="act:${a.id}" ${st.why ? 'disabled' : ''}><span class="ic">${ACT_IC[a.id] ? icon(ACT_IC[a.id], 22) : a.icon}</span><span class="bd"><b>${a.shady ? '☠ ' : ''}${A.actName(S, a)}${rec ? `<i class="rtag">${uh('ui.act.rec')}</i>` : ''}</b><small>${esc(a.desc(S))}</small>${st.why ? `<em>${esc(st.why)}</em>` : ''}</span><span class="cost"><i>${'●'.repeat(a.ap)}</i>${st.cost > 0 ? `<u>${G.money(S, st.cost)}</u>` : ''}</span></button>`;
}
function person(e, btn) {
  return `<div class="cand ${V.pop?.uid === e.uid ? 'on' : ''}" data-a="who:${e.uid}" title="${uh('ui.person.tip')}">${personPicture(e.uid, e.role, 36)}<span class="bd"><b>${esc(e.name)}</b> <small>${ROLES[e.role].name}${e.quirk ? ` · <i class="q">${STAFF_QUIRKS[e.quirk].name}</i>` : ''}${e.red && S?.ideo ? ` · <i class="q red" title="${ivh('ideo.page.redTip')}">${ivh('ideo.page.redTag')}</i>` : ''}</small><br><small>${getLang() === 'en' ? 'Skill' : '能力'} ${e.skill}/10</small> <small>${uh('ui.person.pay', { 月薪: G.money(S, e.salary * G.mod(S, 'salaryMult')) })}</small></span>${btn}</div>`;
}
function candList() {
  const cap = G.teamCap(S);
  return `<h4>${uh('ui.cand.h')}<small>${uh('ui.cand.tip', { 人数: S.staff.length, 上限: cap })}</small></h4>` + (S.cands.length ? S.cands.map(c => {
    const why = S.ap < 1 ? uh('ui.cand.noAp') : S.staff.length >= cap ? uh('ui.cand.full') : S.cash < c.salary * G.mod(S, 'salaryMult') ? uh('ui.cand.noCash') : '';
    return person(c, `<button class="btn sm" data-a="hire:${c.uid}" ${why ? `disabled title="${why}"` : ''}>${uh('ui.cand.hire')}</button>`);
  }).join('') : `<p class="empty">${uh('ui.cand.none')}</p>`);
}
function opsPanel() {
  let h = '';
  if (S.ownModel) {
    // 配额不是硬上限：超出的部分按现货价租。条子按「配额和已租数量里大的那个」画，超出时标一条配额线
    const q = G.quota(S), need = G.inferNeed(S), price = G.gpuPrice(S), over = Math.max(0, S.gpu - q), scale = Math.max(q, S.gpu);
    const note = over ? `<br><b class="over">${uh('ui.gpu.over', { 张数: over })}</b>${uh('ui.gpu.over.text', { 倍数: G.overMult(S).toFixed(1) })}`
      : S.gpu >= q ? `<br>${uh('ui.gpu.full', { 倍数: P['gpu.over0'] })}` : '';
    const brain = G.brainGpu(S);
    h += `<h4 style="border:0;margin-top:0;padding-top:0">${uh('ui.gpu.h')}<small>${uh('ui.gpu.price', { 单价: G.money(S, price), 配额: q })}</small></h4><div class="gpu"><div class="gpubar"><i class="infer" style="width:${pct(Math.min(need, S.gpu), scale)}%"></i><i class="train" style="width:${pct(Math.max(0, S.gpu - need), scale)}%"></i>${over ? `<b class="qline" style="left:${pct(q, scale)}%"></b>` : ''}</div>
    <div class="gpurow"><button class="btn sm" data-a="gpu:min">0</button><button class="btn sm" data-a="gpu:-">−</button><b>${uh('ui.gpu.count', { 张数: S.gpu })}</b><button class="btn sm" data-a="gpu:+">＋</button><button class="btn sm" data-a="gpu:max" title="${uh('ui.gpu.max.tip')}">${uh('ui.gpu.max')}</button></div>
    <small><b style="color:var(--sky)">■</b> ${uh('ui.gpu.infer', { 用了: Math.min(need, S.gpu), 需要: need })}${need > S.gpu ? ` <b class="bad">${uh('ui.gpu.short')}</b>` : ''} · <b style="color:var(--coral)">■</b> ${uh('ui.gpu.train', { 张数: Math.max(0, S.gpu - need) })}<br>${uh('ui.gpu.rent', { 月租: G.money(S, G.gpuRent(S)) })}${note}${brain ? `<br>${uh('ui.gpu.brain', { 卡: `<b>${uh('ui.gpu.brain.n', { 张数: brain })}</b>` })}` : ''}</small></div>`;
  } else {
    h += `<p class="note">${uh('ui.ops.wrapper', { 上游: `<b>${esc(G.rivalName(G.rivalOf(S, S.upstream)))}</b>`, 能力: G.upCap(S).toFixed(0), 账单: G.money(S, G.costs(S).api) })}</p>`;
  }
  if (isOpen(S, 'policy')) h += Object.entries(POLICIES).map(([k, P]) => `<h4>${P.name}</h4><div class="seg">${Object.entries(P.opts).map(([v, o]) => `<button class="${String(S.policies[k]) === v ? 'on' : ''}" data-a="pol:${k}:${v}" title="${esc(o.desc)}">${o.name}</button>`).join('')}</div><small class="note">${esc(P.opts[S.policies[k]].desc)}</small>`).join('');
  return h + `<h4>${uh('ui.acts.h')}</h4>`;
}
function leftPanel() {
  if (!ltabOpen(S, V.ltab)) V.ltab = 'rd';                                  // 教学期间：没开放的页签不显示
  const acts = A.ACTIONS.filter(a => a.tab === V.ltab && (!a.show || a.show(S)) && actOpen(S, a.id)).map(actCard).join('') || (V.ltab === 'ideo' ? '' : `<p class="empty">${uh('ui.acts.none')}</p><button data-a="next">${uh('ui.top.next')}</button>`);
  const recTabs = new Set([...V.recActs].map(id => A.ACT[id].tab));                          // 别的页签里有建议做的事：标个小金点
  return `<aside class="left panel"><nav class="tabs">${A.TABS.filter(t => ltabOpen(S, t.id)).map(t => `<button class="tab ${V.ltab === t.id ? 'on' : ''}" data-a="ltab:${t.id}">${TAB_IC[t.id] ? icon(TAB_IC[t.id], 18) : t.icon}<span>${t.name}</span>${recTabs.has(t.id) && V.ltab !== t.id ? '<i class="tdot"></i>' : ''}</button>`).join('')}</nav>
  <div class="scroll" data-sc="l-${V.ltab}">${V.ltab === 'ops' ? opsPanel() + acts : V.ltab === 'ideo' ? ideoPanel() + (acts ? `<h4>${uh('ui.acts.h')}</h4>` + acts : '') : acts + (V.ltab === 'team' ? candList() : '')}</div></aside>`;
}
// ───────── 意识形态页（深圳版 / 湾区版）─────────
const ibars = I => {
  const N = IDEO.sideName(S), us = I.v === 'us';
  const row = (cls, ic, name, v) => `<div class="ib ${cls}"><span>${ic} ${name}</span><div class="bar"><i style="width:${Math.round(v)}%"></i></div><b>${Math.round(v)}</b></div>`;
  return `<div class="ibars${us ? ' us' : ''}">${row('red', ivh('ideo.page.redIcon', null, us), N.red, I.red)}${row('cap', ivh('ideo.page.capIcon', null, us), N.cap, I.cap)}${us ? row('heat', ivh('ideo.page.heatIcon', null, us), uh('chip.heat'), I.heat || 0) : ''}</div>`;
};
const leanShort = () => { const { v } = IDEO.ideoLean(S), N = IDEO.sideName(S), k = P['ideo.lean.pref']; return v > k ? IDEO.vt(S, 'ideo.page.lean', { 立场: N.red }) : v < -k ? IDEO.vt(S, 'ideo.page.lean', { 立场: N.cap }) : IDEO.vt(S, 'ideo.page.lean.mixed'); };
// 结局：图标、名字、一句话（文本.xlsx「路线之争」的 ideo.page.result.*）
const RESULT_OF = r => (r ? ['icon', 'title', 'desc'].map(k => ivh(`ideo.page.result.${r}.${k}`)) : ['', '', '']);

const heatLine = () => { const I = S.ideo; if (!IDEO.hasHeat(I?.v) || !I.heat) return ''; const r = Math.round((1 - IDEO.heatDrag(S, 'raiseMult')) * 100), b = Math.round((1 - IDEO.heatDrag(S, 'b2bMult')) * 100); return ivh('ideo.page.heatLine', { 压力: `<b class="${I.heat >= P['ideo.heat.half'] ? 'bad' : 'warn'}">${Math.round(I.heat)}</b>`, 估值: r, 订单: b }); };
// 开局这里没有任何按钮：只有公司目标。入股之后是路线之争的进度；走完以后是结局和解锁的行动
function ideoPanel() {
  const I = S.ideo, v = IDEO.verOf(S), g = IDEO.goalOf(S), C = IDEO.castOf(S), reds = S.staff.filter(e => e.red).length;
  let h = `<div class="goal ${I?.result || ''} ${v}"><small>${ivh('ideo.page.goal')}</small><b>${esc(g.name)}</b>${g.desc ? `<small>${esc(g.desc)}</small>` : ''}</div>`;
  if (!I) return h + `<p class="empty">${ivh('ideo.page.empty')}</p>`;
  if (I.on) {
    h += `<h4>${ivh('ideo.page.chain')}<small>${ivh('ideo.page.stage', { 级: Math.min(IDEO.IDEO_LEN, I.n + 1), 总: IDEO.IDEO_LEN })}</small></h4>${ibars(I)}
    <p class="note">${esc(IDEO.leanText(S))}</p>
    <p class="note">${ivh('ideo.page.rule')}<br>${ivh('ideo.page.equity', { 股权: `<b class="${S.equity < IDEO.IDEO_EQUITY ? 'bad' : S.equity < P['ideo.equityWarn'] ? 'warn' : 'good'}">${S.equity.toFixed(0)}%</b>`, 底线: IDEO.IDEO_EQUITY })}${heatLine() ? `<br>${heatLine()}` : ''}${reds ? `<br>${ivh('ideo.page.reds', { 人数: reds })}` : ''}</p>
    <h4>${ivh('ideo.page.cast')}</h4><div class="cast">${['rep', 'red', 'cap'].map(k => `<div class="${k}"><b>${esc(C[k].name)}</b><small>${esc(C[k].role)}</small><p>${esc(C[k].desc)}</p></div>`).join('')}</div>`;
    if (I.picks.length) h += `<h4>${ivh('ideo.page.picks')}</h4><ul class="ipicks">${I.picks.slice(-6).reverse().map(p => `<li class="${p.side}"><small>${ivh('ideo.page.pickN', { 级: p.n })}</small>${esc(historyText(S, p.label))}</li>`).join('')}</ul>`;
    return h;
  }
  const R = RESULT_OF(I.result), st = [];
  h += `<div class="iresult ${I.result} ${v}"><span>${R[0]}</span><div><b>${R[1]}</b><small>${R[2]}</small></div></div>${ibars(I)}`;
  if (heatLine()) h += `<p class="note">${heatLine()}</p>`;
  if (I.plan) st.push(IDEO.vt(S, 'ideo.page.plan', { 日期: G.dateStr(I.plan.due) }));
  if (S.flags.yank) st.push(IDEO.vt(S, 'ideo.page.yank'));
  if (S.flags.bci_ok) st.push(S.ownModel ? IDEO.vt(S, 'ideo.page.bci.model', { 张数: G.brainGpu(S) }) : IDEO.vt(S, 'ideo.page.bci.app', { 降幅: Math.round((1 - P['bci.apiMult']) * 100) }));
  else if (S.flags.bci_on && !S.flags.bci_shut) st.push(IDEO.vt(S, 'ideo.page.bci.on'));
  if (S.flags.utopia_ok) st.push(IDEO.vt(S, 'ideo.page.utopia.ok', { 增长: Math.round((IDEO_FLAG_MODS.utopia_ok.growthMult - 1) * 100) }));
  else if (S.flags.utopia_on && !S.flags.utopia_fail) st.push(IDEO.vt(S, 'ideo.page.utopia.on'));
  if (S.flags.red_cell || S.flags.rose_cell) st.push(IDEO.vt(S, 'ideo.page.cell'));
  if (reds && I.result === 'red') st.push(IDEO.vt(S, 'ideo.page.mark', { 人数: reds }));
  if (st.length) h += `<ul class="istat">${st.map(s => `<li>${esc(s)}</li>`).join('')}</ul>`;
  return h;
}
// 事件窗里的进度条（路线之争的每一级和结局窗）
function ideoStrip(d) {
  if (d.chain !== 'ideo' || !S?.ideo) return '';
  const n = +(/^ideo_(\d+)$/.exec(d.id || '')?.[1] || 0);
  const vars = { 级: n, 总: IDEO.IDEO_LEN, 股权: S.equity.toFixed(0), 底线: IDEO.IDEO_EQUITY };
  const line = n ? (n >= P['ideo.lean.from'] && !V.res ? IDEO.vt(S, 'ideo.page.strip.lean', { ...vars, 倾向: leanShort() }) : IDEO.vt(S, 'ideo.page.strip', vars)) : '';
  return `<div class="pdx-ideo">${ibars(S.ideo)}${line ? `<small>${esc(line)}</small>` : ''}</div>`;
}
// 左翼结局：顶部正中挂一枚徽章（都是原创线稿），下面是新的公司目标。深圳是镰刀锤子；湾区是一朵玫瑰，外加一行小字否认
const EMBLEM_SVG = '<svg viewBox="0 0 100 100" aria-hidden="true"><path d="M41.7 76.2A30 30 0 1 0 41.7 19.8A28.3 28.3 0 1 1 41.7 76.2Z"/><path class="h" d="M44.5 73L27 90"/><path class="h" d="M35 41L79 85"/><rect x="-15" y="-6.5" width="30" height="13" rx="2" transform="translate(30 36) rotate(-45)"/></svg>';
const ROSE_SVG = '<svg viewBox="0 0 100 100" aria-hidden="true"><path class="st" d="M50 57C47 67 53 78 50 92"/><path class="lf" d="M50 73C43 63 31 63 26 70C32 78 43 79 50 73Z"/><path class="lf" d="M51 81C57 72 69 71 74 77C69 85 58 86 51 81Z"/><path class="p1" d="M29 37C28 25 36 17 43 20C46 13 55 13 58 20C65 17 73 25 71 37C69 50 60 59 50 59C40 59 31 50 29 37Z"/><path class="p2" d="M36 36C36 28 42 23 48 25C53 21 59 24 62 30C66 36 63 46 56 50C49 53 40 50 37 44"/><path class="p2" d="M44 35C44 30 49 28 53 30C57 32 57 38 53 41C49 43 46 40 47 36"/></svg>';
function emblemHTML() {
  if (!S || (V.theme !== 'soviet' && V.theme !== 'rose')) return '';
  const g = IDEO.goalOf(S).name, us = V.theme === 'rose';
  return `<div class="emblem${us ? ' rose' : ''}" title="${esc(g)}"><i class="medal">${us ? ROSE_SVG : EMBLEM_SVG}</i><span>${esc(g)}</span>${us ? `<small>${ivh('ideo.page.emblem', null, true)}</small>` : ''}</div>`;
}
// 湾区的哈桑·拍客彩蛋：插画上叠一个卡通主播（原创形象，不是任何真人的肖像）
const rightTabs = () => [['board', 'board'], ['diplomacy','board'], ['chain', 'pin'], ['team', 'team'], ['safe', 'safe'], ['perks', 'cards'], ['fin', 'ledger'], ['log', 'news']].map(([id, ic]) => [id, icon(ic, 18), id==='diplomacy' ? dipText('diplomacy') : text('ui.rtab.' + id)]);
// 情境日志：进行中的特殊项目 + 各条事件链的进展
function chainTab() {
  const proj = S.projects.map(p => {
    const rate = G.projectRate(S, p), left = Math.max(0, p.need - p.done), ch = chainInfo(p.chain);
    const eta = left <= 0 ? uh('ui.proj.check') : p.kind === 'ap' ? uh('ui.proj.apOnly') : rate > 0.01 ? uh('ui.proj.eta', { 月数: Math.ceil(left / rate) }) : uh('ui.proj.stalled');
    return `<div class="proj"><b>${ch ? ch.icon : '📌'} ${esc(tr(p.name))}</b><small>${esc(tr(p.desc))}</small><div class="bar"><i style="width:${pct(p.done, p.need)}%"></i></div><small>${uh('ui.proj.line', { 类型: KIND_NAME[p.kind], 进度: eta, 日期: G.dateStr(p.due) })}${p.due - S.t <= P['advice.proj.urgent'] && left > 0 ? ` <b class="bad">${uh('ui.proj.late')}</b>` : ''}</small><button class="btn sm" data-a="push:${p.uid}" ${S.ap < 1 || left <= 0 ? 'disabled' : ''}>${uh('ui.proj.push')}</button></div>`;
  }).join('');
  const logs = Object.values(S.chains).sort((a, b) => (a.done ? 1 : 0) - (b.done ? 1 : 0) || b.t - a.t).map(c => {
    const ch = chainInfo(c.id) || { title: c.id, icon: '📜' };
    return `<div class="chainlog ${c.done ? 'done' : ''}"><b>${ch.icon} ${ch.title}</b>${c.done ? `<i>${uh('ui.chain.done')}</i>` : ''}${c.notes.slice().reverse().map(n => `<p><small>${G.dateStr(n.t)}</small>${esc(historyText(S, n.text))}</p>`).join('')}</div>`;
  }).join('');
  return (proj || `<p class="empty">${uh('ui.proj.none')}</p>`) + (logs ? `<h4>${uh('ui.chain.log')}</h4>${logs}` : '');
}
function dipWhyText(code, st) {
  switch (code) {
    case 'over': return tr('对局已结束');
    case 'notStarted': return fill(esc(tr('需至{日期}开启外交')), { 日期: G.dateStr(st.dipStart) });
    case 'usedThisMonth': return tr('本月外交行动已用完');
    case 'hostile': return tr('敌对时拒绝谈判');
    case 'noConsent': return tr('对方好感或信任不足');
    case 'brokenTrust': return tr('对方曾失信或信任已破产');
    case 'playerLowOpinion': return tr('我方对其评价过低');
    case 'alreadyInPact': return tr('我方已有生效盟约');
    case 'targetInPact': return tr('对方已有盟约');
    case 'notLeader': return tr('需向盟主发起申请');
    case 'blockadingYou': return tr('对方正在封锁我方');
    case 'pactFull': return tr('盟约成员已达上限');
    case 'notApproved': return tr('尚未获盟约成员同意');
    case 'alliesDisapprove': return tr('盟友尚未全部认可');
    case 'needAlly': return tr('需要盟友 ≥ 1');
    case 'isAlly': return tr('对方为当前盟友');
    case 'noEmbargoClause': return tr('当前盟约未含共同封锁条款');
    case 'alreadyBlockading': return tr('盟约已有封锁目标');
    case 'allyTrustLow': return tr('与盟友信任尚未达标');
    case 'insufficientVotes': return tr('盟约投票赞成票不足');
    case 'notBlockading': return tr('对方当前未封锁我方');
    case 'noCash': return tr('资金不足');
    case 'noEquity': return tr('股权不足');
    case 'guarded': return tr('已在防护期内');
    case 'waitRival': return tr('等待对方回应报价');
    case 'waitNextMonth': return tr('下月才可继续出价');
    case 'maxRounds': return tr('已达最大出价轮次');
    case 'noPact': return tr('当前未加入盟约');
    case 'noBlockade': return tr('当前未发起封锁');
    default: return '';
  }
}
const richSigned = n => {
  const v = Math.round(n);
  const s = v > 0 ? `+${v}` : String(v);
  return v > 0 ? `[好:${s}]` : v < 0 ? `[坏:${s}]` : `[中:${s}]`;
};
function dipOpinionSentence(detail) {
  switch (detail.opinionCode) {
    case 'hostile': return tr('关系敌对，拒绝一切善意接触。');
    case 'allied': return tr('当前盟友，彼此保持合作互信。');
    case 'brokenTrust': return tr('曾有失信记录，信任恢复前不会再签约。');
    case 'open': return tr('态度开放，愿意商谈结盟或停火。');
    default: return tr('对你仍有戒心，需提高好感或信任才愿签约。');
  }
}
function dipEdgeColor(status) { return status === 'allied' ? '#5fd39a' : status === 'hostile' ? '#ff7a72' : '#7b879c'; }
function dipEdgeWidth(trustVal) { return (1.6 + G.clamp((trustVal + 30) / 130, 0, 1) * 3.8).toFixed(2); }
function dipStatusLabel(status) { return dipText(status === 'allied' ? 'allied' : status === 'hostile' ? 'hostile' : 'neutral'); }

function diplomacyGraphHTML(graph, selectedId) {
  const cx = 220, cy = 172, rx = 154, ry = 122;
  const coords = { player: [cx, cy] };
  const rivals = graph.nodes.filter(n => !n.isPlayer);
  rivals.forEach((n, i) => {
    const rad = (-90 + i * 60) * Math.PI / 180;
    coords[n.id] = [Math.round(cx + rx * Math.cos(rad)), Math.round(cy + ry * Math.sin(rad))];
  });
  const lines = graph.edges.map(e => {
    const [x1, y1] = coords[e.a], [x2, y2] = coords[e.b];
    const col = dipEdgeColor(e.status), w = dipEdgeWidth(e.trust);
    let dPath;
    if (e.dashed) {
      const mx = (x1 + x2) / 2, my = (y1 + y2) / 2;
      const dx = x2 - x1, dy = y2 - y1, len = Math.hypot(dx, dy) || 1;
      const distCenter = Math.abs((cx - x1) * dy - (cy - y1) * dx) / len;
      if (distCenter < 44) {
        const nx = -dy / len, ny = dx / len;
        dPath = `M${x1} ${y1} Q${Math.round(mx + nx * 56)} ${Math.round(my + ny * 56)} ${x2} ${y2}`;
      } else {
        dPath = `M${x1} ${y1} L${x2} ${y2}`;
      }
    } else {
      dPath = `M${x1} ${y1} L${x2} ${y2}`;
    }
    return `<path class="dip-edge" data-ea="${e.a}" data-eb="${e.b}" d="${dPath}" stroke="${col}" stroke-width="${w}" ${e.dashed ? 'stroke-dasharray="6 5"' : ''} fill="none" stroke-linecap="round"/>`;
  }).join('');
  const nodesHTML = graph.nodes.map(n => {
    const [x, y] = coords[n.id];
    const leftPct = (x / 440 * 100).toFixed(2), topPct = (y / 344 * 100).toFixed(2);
    const active = selectedId === n.id;
    const badge = n.isPlayer ? tr('我方') : dipStatusLabel(n.status);
    const icons = `${n.hostile ? `<span class="dip-ni hostile" title="${esc(dipText('hostile'))}">⚔</span>` : ''}${n.blockaded ? `<span class="dip-ni block" title="${esc(tr('被封锁'))}">🚫</span>` : ''}${n.invited ? `<span class="dip-ni inv" title="${esc(tr('已邀约'))}">✉</span>` : ''}`;
    return `<button class="dip-node ${n.isPlayer ? 'me' : n.status} ${active ? 'on' : ''}" data-a="dipSelect:${esc(n.id)}" data-node="${esc(n.id)}" style="left:${leftPct}%;top:${topPct}%"><b>${esc(n.name)}</b><span class="dip-node-meta"><i class="dip-pill ${n.isPlayer ? 'me' : n.status}">${esc(badge)}</i>${icons}</span></button>`;
  }).join('');
  return `<div class="dip-graph-pane"><div class="dip-graph-wrap"><svg class="dip-svg" viewBox="0 0 440 344" preserveAspectRatio="none" aria-hidden="true">${lines}</svg>${nodesHTML}</div>
    <div class="dip-legend"><span><i class="lg-line solid good"></i>${esc(dipText('allied'))}</span><span><i class="lg-line solid mid"></i>${esc(dipText('neutral'))}</span><span><i class="lg-line solid bad"></i>${esc(dipText('hostile'))}</span><span><i class="lg-line dash mid"></i>${esc(tr('对手间关系'))}</span><span>${esc(tr('线宽＝信任'))}</span></div></div>`;
}

function dipActionCardHTML(title, sub, cost, actionId, whyText, extraHTML = '', danger = false) {
  const off = !!whyText || !actionId;
  const costTag = cost > 0 ? `<span class="dip-card-cost">${esc(G.money(S, cost))}</span>` : '';
  return `<div class="dip-act-card ${off ? 'off' : ''} ${danger ? 'danger' : ''}">
    <div class="dip-act-head"><b>${esc(title)}</b>${costTag}</div>
    ${sub ? `<p class="dip-act-sub">${esc(sub)}</p>` : ''}
    ${extraHTML}
    ${off ? `<em class="dip-act-why">${esc(whyText)}</em>` : ''}
    <button class="btn sm ${off ? '' : 'go'}" data-a="dipExec:${esc(actionId)}" ${off ? 'disabled' : ''}>${esc(off ? tr('暂不可用') : tr('执行'))}</button>
  </div>`;
}

function diplomacyDetailHTML(st) {
  if (!st) return '';
  if (st.isPlayer) {
    const p = st.pact;
    const cards = [];
    if (p) {
      cards.push(dipActionCardHTML(tr('退出当前盟约'), p.targetName ? tr('封锁期间退出将构成背刺') : p.clausesText, 0, st.leaveId, dipWhyText(st.leaveWhy, st), '', !!p.targetName));
      if (st.tradeId) cards.push(dipActionCardHTML(fill(esc(tr('私下与{目标}交易')), { 目标: p.targetName }), tr('出卖封锁盟约换取资金（构成背刺）'), 0, st.tradeId, dipWhyText(st.tradeWhy, st), '', true));
    }
    for (const g of st.guards) {
      const sub = g.guardedUntil ? fill(esc(tr('防护至{日期}')), { 日期: G.dateStr(g.guardedUntil) }) : tr('可防挖角并终止针对此人的竞价');
      cards.push(dipActionCardHTML(fill(esc(tr('培养留任 · {人选}')), { 人选: g.name }), sub, g.trainCost, g.trainId, dipWhyText(g.trainWhy, st)));
      cards.push(dipActionCardHTML(fill(esc(tr('股权激励 · {人选}')), { 人选: g.name }), `${sub} · -${g.equityPct}%`, 0, g.equityId, dipWhyText(g.equityWhy, st)));
    }
    return `<div class="dip-detail-head"><div><h3>${esc(st.name)} <span class="dip-pill me">${esc(tr('我方'))}</span></h3>
      <p class="dip-meta-line">${p ? fill(esc(tr('当前盟约：{成员} · 至{日期}')), { 成员: p.members.map(m => m.name).join(' / '), 日期: G.dateStr(p.until) }) : esc(tr('当前未加入任何盟约'))}</p>
      <p class="dip-meta-line">${esc(dipText('res'))} +${st.talentRes} · ${esc(dipText('biz'))} +${st.talentBiz}</p></div></div>
      <h4>${esc(tr('可用外交行动'))}</h4>
      <div class="dip-actions-grid">${cards.length ? cards.join('') : `<p class="empty">${esc(tr('暂无可防守的关键人物'))}</p>`}</div>`;
  }
  const relPct = G.clamp((st.rel + 100) / 2, 0, 100), trPct = G.clamp((st.trust + 100) / 2, 0, 100);
  const terms = treatyDurations(), chosenDur = V.dip.duration ?? terms.default, chosenTerm = V.dip.term || 'compact', chosenMethod = V.dip.blockMethod || 'gpu';
  const months = Array.from({ length: terms.max - terms.min + 1 }, (_, i) => terms.min + i);
  const treaties = treatyOptions();
  const rival = G.rivalOf(S, st.id), ceoView = rival && rivalCeoView(rival, S);
  const cards = [];

  // 1. Pact / Alliance card
  const pa = st.pactAction;
  if (pa.kind === 'accept') {
    cards.push(dipActionCardHTML(tr('接受盟约邀请'), tr('接受对方发来的盟约提案'), pa.cost, pa.id, dipWhyText(pa.why, st)));
  } else if (pa.kind === 'leave') {
    cards.push(dipActionCardHTML(tr('退出盟约'), pa.betrays ? tr('封锁期间退出将构成背刺') : tr('和平退出当前盟约'), pa.cost, pa.id, dipWhyText(pa.why, st), '', pa.betrays));
  } else if (pa.kind === 'approve') {
    cards.push(dipActionCardHTML(tr('同意接纳加入'), tr('同意对方加入我方所在盟约'), pa.cost, pa.id, dipWhyText(pa.why, st)));
  } else if (pa.kind === 'join') {
    cards.push(dipActionCardHTML(tr('申请加入盟约'), st.otherPact ? st.otherPact.clausesText : '', pa.cost, pa.id, dipWhyText(pa.why, st)));
  } else {
    const selHTML = `<div class="dip-inline-ctrls">
      <select id="dip-term" aria-label="${esc(tr('盟约条款'))}">${treaties.map(t => `<option value="${esc(t.id)}" ${t.id === chosenTerm ? 'selected' : ''}>${esc(t.label)}</option>`).join('')}</select>
      <select id="dip-duration" aria-label="${esc(dipText('duration'))}">${months.map(m => `<option value="${m}" ${m === chosenDur ? 'selected' : ''}>${m}${esc(tr('个月'))}</option>`).join('')}</select>
    </div>`;
    cards.push(dipActionCardHTML(tr('提议结盟'), tr('缔结双边盟约并建立长期互信'), pa.cost, pa.id, dipWhyText(pa.why, st), selHTML));
  }

  // 2. Blockade / Trade card
  const ba = st.blockAction;
  if (ba.kind === 'trade') {
    cards.push(dipActionCardHTML(tr('私下交易'), tr('背刺盟友并向封锁目标换取收益'), ba.cost, ba.id, dipWhyText(ba.why, st), '', true));
  } else {
    const methods = [['gpu', tr('算力')], ['eco', tr('生态')], ['press', tr('舆论')]];
    const segHTML = `<div class="dip-method-pills">${methods.map(([id, label]) => `<button class="dip-mpill ${chosenMethod === id ? 'on' : ''}" data-a="dipBlockMethod:${id}">${esc(label)}</button>`).join('')}</div>`;
    cards.push(dipActionCardHTML(tr('发起封锁'), dipText(chosenMethod), ba.cost, ba.id, dipWhyText(ba.why, st), segHTML));
  }

  // 3. Negotiate relief card
  const na = st.negotiateAction;
  cards.push(dipActionCardHTML(tr('商谈解除封锁'), tr('与对方盟主沟通以平和解除封锁'), na.cost, na.id, dipWhyText(na.why, st)));

  // 4. Report monopoly card
  const ra = st.reportAction;
  cards.push(dipActionCardHTML(tr('举报垄断'), tr('向监管举报对方封锁联盟并施压'), ra.cost, ra.id, dipWhyText(ra.why, st)));

  // 5. Bribe card (when blockading player)
  if (st.bribeAction) {
    const bri = st.bribeAction;
    cards.push(dipActionCardHTML(tr('出价策反'), tr('收买该成员脱离对我方的封锁'), bri.cost, bri.id, dipWhyText(bri.why, st)));
  }

  // 6. Poach / Bid cards
  for (const po of st.poachActions) {
    const title = po.kind === 'poach' ? fill(esc(tr('挖角 · {人选}')), { 人选: po.personName })
      : po.kind === 'counter' ? fill(esc(tr('反报价 · {人选}')), { 人选: po.personName })
        : fill(esc(tr('追加报价 · {人选}')), { 人选: po.personName });
    const sub = po.kind === 'poach'
      ? (po.willBetray ? tr('挖角当前盟友将立刻构成背刺') : tr('挖走核心高管可提升我方能力'))
      : fill(esc(tr('第 {回合}/{上限} 轮竞价')), { 回合: po.round, 上限: po.maxRounds });
    cards.push(dipActionCardHTML(title, sub, po.cost, po.id, dipWhyText(po.why, st), '', !!po.willBetray));
  }

  return `<div class="dip-detail-head">${personPicture(st.id, 'biz', 60)}<div class="dip-head-info">
    <div class="dip-head-title"><h3>${esc(st.name)}</h3><span class="dip-pill ${st.status}">${esc(dipStatusLabel(st.status))}</span>${st.blockaded ? `<span class="dip-pill hostile">${esc(tr('被封锁'))}</span>` : ''}</div>
    <p class="dip-meta-line">${esc(st.boss)} · ${esc(st.style)} · #${st.rank} (${st.bench.toFixed(1)})</p>
    ${ceoView ? `<p class="dip-meta-line">${esc(ceoView.recent)}</p>` : ''}
  </div></div>
  <div class="dip-meters">
    <div class="dip-meter-row"><span>${esc(tr('好感'))}</span><div class="bar"><i style="width:${relPct}%;background:${st.rel >= 0 ? 'var(--good)' : 'var(--bad)'}"></i></div><span class="dip-mv">${richSigned(st.rel)}</span></div>
    <div class="dip-meter-row"><span>${esc(tr('信任'))}</span><div class="bar"><i style="width:${trPct}%;background:${st.trust >= 30 ? 'var(--good)' : st.trust < 0 ? 'var(--bad)' : 'var(--gold)'}"></i></div><span class="dip-mv">${richSigned(st.trust)}</span></div>
  </div>
  <div class="dip-opinion-box"><b>${uh('ceo.opinion')}：</b><span>${esc(dipOpinionSentence(st))}</span>${st.invited ? ` <span class="dip-pill allied">${esc(tr('已向你发出盟约邀请'))}</span>` : ''}${st.otherPact ? `<br><small>${esc(fill(esc(tr('所属盟约：{成员} · 至{日期}')), { 成员: st.otherPact.members.join(' / '), 日期: G.dateStr(st.otherPact.until) }))}</small>` : ''}</div>
  <h4>${esc(tr('可用外交行动'))}</h4>
  <div class="dip-actions-grid">${cards.join('')}</div>`;
}

function diplomacyBottomHTML(bot, activeTab) {
  const tabs = [
    ['pacts', tr('盟约'), bot.pacts.length],
    ['blockades', tr('封锁'), bot.blockades.length],
    ['bids', tr('挖角报价'), bot.bids.length],
  ];
  let rows = '';
  if (activeTab === 'pacts') {
    rows = bot.pacts.length ? bot.pacts.map(p => `<div class="dip-brow">
      <b>${esc(p.members.join(' / '))}</b>
      <span>${esc(p.clausesText)}${p.votes != null ? ` · ${esc(dipText('ballot', { 同意: p.votes, 总数: p.voters }))}` : ''}${p.targetName ? ` · ${esc(p.methodName)} → ${esc(p.targetName)}` : ''}</span>
      <span class="dip-bdate">${esc(fill(esc(tr('至 {日期}')), { 日期: G.dateStr(p.until) }))}</span>
    </div>`).join('') : `<p class="empty">${esc(tr('暂无生效盟约'))}</p>`;
  } else if (activeTab === 'blockades') {
    rows = bot.blockades.length ? bot.blockades.map(b => `<div class="dip-brow">
      <b>${esc(b.initiators.join(' / '))} → ${esc(b.targetName)}</b>
      <span>${esc(b.methodName)} · ${esc(fill(esc(tr('强度 {强度}')), { 强度: b.power }))}</span>
      <span class="dip-bdate">${esc(fill(esc(tr('每成员 {金额}/月')), { 金额: G.money(S, b.monthlyCost) }))}</span>
    </div>`).join('') : `<p class="empty">${esc(tr('当前无进行中的封锁'))}</p>`;
  } else {
    rows = (bot.bids.length ? bot.bids.map(b => `<div class="dip-brow">
      <b>${esc(b.personName)}（${esc(b.toName)}）</b>
      <span>${esc(fill(esc(tr('第 {回合}/{上限} 轮 · 最高 {金额}（{公司}） · 待 {下家} 回应')), { 回合: b.round, 上限: b.maxRounds, 金额: G.money(S, b.price), 公司: b.highName, 下家: b.nextName }))}</span>
      ${b.canRespond ? `<button class="btn sm go" data-a="dipExec:${esc(b.actionId)}">${esc(b.isCounter ? tr('反报价') : tr('追加报价'))} ${esc(G.money(S, b.nextAmount))}</button>` : ''}
    </div>`).join('') : `<p class="empty">${esc(tr('当前无进行中的挖角竞价'))}</p>`)
      + (bot.people.length ? `<div class="dip-people-note">${bot.people.map(p => `<span>${esc(p.personName)} → ${esc(p.ownerName)}</span>`).join(' · ')}</div>` : '');
  }
  return `<div class="dip-bottom"><div class="dip-btabs">${tabs.map(([id, label, count]) => `<button class="dip-btab ${activeTab === id ? 'on' : ''}" data-a="dipTab:${id}">${esc(label)} <i>${count}</i></button>`).join('')}</div><div class="dip-blist scroll" data-sc="dip-blist">${rows}</div></div>`;
}

function diplomacyModalHTML() {
  if (!V.dip?.open || !S) return '';
  const ov = diplomacyOverview(S);
  const graph = diplomacyGraph(S);
  const target = V.dip.target || S.rivals[0]?.id || 'openbi';
  const detail = diplomacyTargetState(S, target, V.dip.duration, V.dip.term, V.dip.blockMethod);
  const bottomData = diplomacyBottomData(S);
  const quotaText = !ov.unlocked && S.t < ov.dipStart
    ? fill(esc(tr('{日期}开启外交')), { 日期: G.dateStr(ov.dipStart) })
    : `${tr('本月可用外交行动')} ${ov.actionLeft}/1`;
  return `<div class="veil"><section class="dip-modal panel" role="dialog" aria-modal="true" aria-label="${esc(dipText('diplomacy'))}">
    <header class="dip-head">
      <h2 class="dip-title">${icon('board', 20)} ${esc(dipText('diplomacy'))}</h2>
      <span class="dip-quota ${ov.actionLeft ? 'on' : 'off'}">${esc(quotaText)}</span>
      <span class="dip-head-spacer"></span>
      ${langButton()}
      <button class="x dip-close" data-a="dipClose" aria-label="${uh('ui.back')}">✕</button>
    </header>
    <div class="dip-main">
      ${diplomacyGraphHTML(graph, target)}
      <div class="dip-detail-pane scroll" data-sc="dip-detail">${diplomacyDetailHTML(detail)}</div>
    </div>
    ${diplomacyBottomHTML(bottomData, V.dip.tab || 'pacts')}
  </section></div>`;
}

function rightBody() {
  if (V.rtab === 'diplomacy') {
    const ov = diplomacyOverview(S);
    const quotaSub = !ov.unlocked && S.t < ov.dipStart
      ? fill(esc(tr('{日期}开启')), { 日期: G.dateStr(ov.dipStart) })
      : ov.actionLeft ? tr('本月可用') : tr('本月已用完');
    return `<div class="dip-entry">
      <div class="dip-entry-head"><b>${esc(dipText('diplomacy'))}</b><span class="dip-quota ${ov.actionLeft ? 'on' : 'off'}">${ov.actionLeft}/1</span></div>
      <div class="dip-entry-grid">
        <div class="dip-stat"><span>${esc(tr('同盟数'))}</span><b class="${ov.alliedCount ? 'good' : ''}">${ov.alliedCount}</b></div>
        <div class="dip-stat"><span>${esc(tr('敌对数'))}</span><b class="${ov.hostileCount ? 'bad' : ''}">${ov.hostileCount}</b></div>
        <div class="dip-stat"><span>${esc(tr('本月行动'))}</span><b>${ov.actionLeft}/1</b></div>
      </div>
      <p class="note">${esc(quotaSub)} · ${esc(fill(esc(tr('盟约 {盟约} · 封锁 {封锁} · 竞价 {竞价}')), { 盟约: ov.pactCount, 封锁: ov.blockadeCount, 竞价: ov.bidCount }))}</p>
      <button class="btn go dip-open-btn" data-a="dipOpen">${esc(tr('打开外交'))}</button>
    </div>`;
  }
  if (V.rtab === 'board') {
    const rows = G.board(S), max = Math.max(...rows.map(r => r.bench)), min = Math.min(...rows.map(r => r.bench)) - 6;
    return `<div class="lb">${rows.map((r, i) => {
      const rival = G.rivalOf(S, r.id), ceo = rival && rivalCeoView(rival,S);
      return `<div class="row ${r.me ? 'me' : ''}"><span class="rk">${i + 1}</span><span class="nm"><b>${esc(r.name)}</b><small>${esc(r.model)}</small></span><span class="bar"><i style="width:${Math.max(4, (r.bench - min) / (max - min) * 100)}%;background:${r.me ? S.co.brand || '#ff6b4a' : rival?.color || '#888'}"></i></span><span class="sc">${r.bench.toFixed(1)}</span></div>
        ${ceo ? `<div class="rival-detail">${personPicture(r.id, 'biz', 36)} <b>${esc(ceo.style)}</b> · ${esc(ceo.opinion)}<br>${esc(ceo.recent)}</div>` : ''}`;
    }).join('')}</div>
    <p class="note">${S.ownModel ? uh('ui.board.note.own', { 前沿: G.frontier(S.t).toFixed(1), 火候: G.myCap(S).toFixed(1) }) : uh('ui.board.note', { 前沿: G.frontier(S.t).toFixed(1) })}</p>`;
  }
  if (V.rtab === 'chain') return chainTab();
  if (V.rtab === 'team') return `<p class="note">${uh('ui.team.note', { 人数: S.staff.length, 上限: G.teamCap(S), 月薪: G.money(S, G.costs(S).salary) })}</p>` + (S.staff.length ? S.staff.map(e => person(e, `<button class="btn sm ghost" data-a="fire:${e.uid}" title="${uh('ui.team.fire', { 月数: P['fire.payMonths'] })}">✕</button>`)).join('') : `<p class="empty">${uh('ui.team.none')}</p>`);
  if (V.rtab === 'safe') return (S.dirt.length ? S.dirt.map(d => `<div class="dirt"><b>${esc(tr(d.name))}</b>${DIRT[d.type]?.crime ? `<i>${uh('ui.dirt.crime')}</i>` : ''}<div class="bar"><i style="width:${Math.min(100, d.sev * 2.5)}%"></i></div><small>${uh('ui.dirt.line', { 严重度: Math.round(d.sev), 日期: G.dateStr(d.t) })}</small></div>`).join('') : `<p class="empty">${uh('ui.dirt.none')}</p>`)
    + `<p class="note">${uh('ui.dirt.note')}<br>${uh('ui.dirt.exposed', { 累计: Math.round(S.exposed), 违法: S.exposedCrime >= P['ui.crimeShow'] ? uh('ui.dirt.exposedCrime', { 违法: Math.round(S.exposedCrime), 经侦线: P['scandal.probeLine'] }) : '' })}</p>`;
  if (V.rtab === 'perks') {
    const temps = S.temp.filter(t => t.until - S.t < 900).map(t => `<li>${MOD_NAME[t.key] || t.key} ${t.mult != null ? '×' + t.mult : (t.add > 0 ? '+' : '') + t.add}<small> ${uh('ui.perks.left', { 月数: t.until - S.t })}</small></li>`).join('');
    return (S.perks.length ? S.perks.map(id => `<div class="perk r${PERK[id].r}"><span>${PERK[id].icon}</span><div><b>${PERK[id].name}</b><small>${PERK[id].desc}</small></div></div>`).join('') : `<p class="empty">${uh('ui.perks.none')}</p>`)
      + (S.feats.length ? `<h4>${uh('ui.perks.feats')}</h4><div class="feats">${S.feats.map(id => `<span title="${esc(FEAT[id].desc)}">${FEAT[id].icon} ${FEAT[id].name}</span>`).join('')}</div>` : '')
      + (temps ? `<h4>${uh('ui.perks.temps')}</h4><ul class="temps">${temps}</ul>` : '')
      + `<h4>${uh('ui.perks.founder', { 名字: esc(playerName(S, 'name')) })}</h4><div class="feats">${ATTRS.map(a => `<span title="${a.desc}">${a.icon} ${a.name} ${S.founder.attrs[a.id]}</span>`).join('')}</div><div class="feats">${S.founder.traits.map(id => `<span title="${esc(TRAIT[id].desc)}">${TRAIT[id].icon} ${TRAIT[id].name}</span>`).join('')}</div>`;
  }
  if (V.rtab === 'fin') {
    const rv = G.revenue(S), cs = G.costs(S), net = rv.total - cs.total, row = (n, v, neg) => (v > 0.05 ? `<div class="fr"><span>${n}</span><b class="${neg ? 'bad' : 'good'}">${G.money(S, neg ? -v : v, true)}</b></div>` : '');
    return `<h4 style="border:0;margin-top:0;padding-top:0">${uh('ui.fin.rev')}</h4>${row(uh('ui.fin.sub'), rv.sub)}${row(uh('ui.fin.api'), rv.api)}${row(uh('ui.fin.b2b'), rv.b2b)}<h4>${uh('ui.fin.cost')}</h4>${row(uh('ui.fin.salary'), cs.salary, 1)}${row(uh('ui.fin.rent'), cs.rent, 1)}${row(uh('ui.fin.gpu'), cs.gpu, 1)}${row(uh('ui.fin.upstream'), cs.api, 1)}${row(uh('ui.fin.misc'), cs.misc, 1)}
    <div class="fr tot"><span>${uh('ui.fin.net')}</span><b class="${net < 0 ? 'bad' : 'good'}">${G.money(S, net, true)}</b></div>
    <p class="note">${uh('ui.fin.market', { 赛道: TRACKS[S.co.track].name, 盘子: G.fmtUsers(G.market(S)), 份额: (G.shareCap(S) * 100).toFixed(0), 体验: S.quality.toFixed(0) })}${S.stage < STAGES.length - 2 ? `<br>${uh('ui.fin.next', { 轮次: STAGES[S.stage + 1].name, 用户: G.fmtUsers(STAGES[S.stage + 1].users), 收入: G.money(S, STAGES[S.stage + 1].rev) })}` : ''}${S.vam ? `<br><b class="bad">${uh('ui.fin.vam')}</b>${uh('ui.fin.vam.text', { 日期: G.dateStr(S.vam.due), 目标: G.fmtUsers(S.vam.target) })}` : ''}</p>`;
  }
  return S.log.map(l => `<div class="lg"><small>${G.dateStr(l.t)}</small>${esc(rivalLogText(S, l))}</div>`).join('');
}
function rightPanel() {
  if (!rightOpen(S)) return '';                                             // 教学第一个月：右边先不出现
  const tabs = rightTabs().filter(([id]) => rtabOpen(S, id));
  if (!tabs.some(([id]) => id === V.rtab)) V.rtab = tabs[0]?.[0] || 'team';
  const g = (id, ic, name, v, color, tip) => !gaugeOpen(S, id) ? '' : `<div class="g" data-k="${id}" title="${tip}"><span>${ic} ${name}</span><div class="bar"><i style="width:${Math.round(v)}%;background:${color}"></i></div><b>${Math.round(v)}</b></div>`;
  const badge = id => (id === 'safe' && S.dirt.length ? ` ${S.dirt.length}` : id === 'chain' && S.projects.length ? ` ${S.projects.length}` : '');
  return `<aside class="right panel"><div class="gauges">${g('hype', icon('flame', 14), uh('ui.gauge.hype'), S.hype, '#ff6b4a', uh('ui.gauge.hype.tip'))}${g('rep', icon('star', 14), uh('ui.gauge.rep'), S.rep, '#e0a100', uh('ui.gauge.rep.tip'))}${g('morale', icon('smile', 14), uh('ui.gauge.morale'), S.morale, '#2ec4a6', uh('ui.gauge.morale.tip'))}${g('reg', icon('bank', 14), uh('ui.gauge.reg'), S.reg, '#3a4460', uh('ui.gauge.reg.tip', { 过高: P['reg.high'] }))}${g('bubble', icon('bubble', 14), uh('ui.gauge.bubble'), S.bubble, '#7b5cff', uh('ui.gauge.bubble.tip'))}${g('dirt', icon('bomb', 14), uh('ui.gauge.dirt'), Math.min(100, G.dirtTotal(S)), '#111', uh('ui.gauge.dirt.tip'))}</div>
  <nav class="tabs">${tabs.map(([id, ic, n]) => `<button class="tab ${V.rtab === id ? 'on' : ''}" data-a="rtab:${id}">${ic}<span>${n}${badge(id)}</span></button>`).join('')}</nav><div class="scroll" data-sc="r-${V.rtab}">${rightBody()}</div></aside>`;
}
function bottom() {
  const items = [];
  if (S.ownModel && isOpen(S, 'model')) {
    const free = Math.max(0, S.gpu - G.inferNeed(S)), gain = S.furnace?.on ? free * G.researchEff(S) * DATA_SOURCES[S.furnace.data].mult : 0, cur = G.myCap(S), nxt = G.capOf(G.baseE(S.t) + S.E + gain);
    // 模型达标时点这里发布，集群空闲时点这里租卡
    const rel = actOpen(S, 'release') && !A.actionState(S, A.ACT.release).why, cold = gain <= 0 && ltabOpen(S, 'ops');
    const link = rel ? ` data-a="act:release" title="${uh('ui.w.release.tip')}"` : cold ? ` data-a="ltab:ops" title="${uh('ui.w.cold.tip')}"` : '';
    items.push(`<div data-k="tech" class="w furnace ${gain > 0 ? 'on' : ''}${rel ? ' ready' : ''}"${link}><span class="big">${gain > 0 ? '🖥️' : '⏸'}</span><div><b>${uh('ui.w.furnace', { 火候: cur.toFixed(1) })}</b> <small>${rel ? uh('ui.w.ready') : gain > 0 ? uh('ui.w.gain', { 涨: (nxt - cur).toFixed(2) }) : uh('ui.w.cold')}</small><br><small>${uh('ui.w.stats', { 现役: S.model ? S.model.cap.toFixed(1) : '—', 榜首: Math.max(...S.rivals.map(r => r.bench)).toFixed(1), 数据: DATA_SOURCES[S.furnace?.data || 'open'].name })}</small></div></div>`);
  }
  {                                                                          // 体验从第一个月就摆出来（第一课改的就是它）；研发空着：点一下直接开下一个功能冲刺
    const idle = !S.sprint && actOpen(S, 'sprint') && !A.ACT.sprint.block(S), now = idle && S.ap >= A.ACT.sprint.ap;
    const link = idle ? ` data-a="${now ? 'act:sprint' : 'ltab:rd'}" title="${now ? uh('ui.w.sprint.tip') : uh('ui.w.noAp.tip')}"` : '';
    items.push(`<div data-k="quality" class="w${idle ? ' ready' : ''}"${link}><span class="big">${TRACKS[S.co.track].icon}</span><div><b>${uh('ui.w.product', { 赛道: TRACKS[S.co.track].name, 体验: S.quality.toFixed(0) })}</b><br><small>${S.sprint ? uh('ui.w.dev', { 功能: FEAT[S.sprint.id].name, 进度: Math.round(S.sprint.done / S.sprint.need * 100) }) : idle ? (now ? uh('ui.w.idle') : uh('ui.w.idleLater')) : actOpen(S, 'sprint') ? uh('ui.w.allDone') : uh('impact.why.quality')}</small></div></div>`);
  }
  if (S.projects.length) { const p = S.projects[0]; items.push(`<div class="w" data-a="rtab:chain" style="cursor:pointer"><span class="big">📌</span><div><b>${uh('ui.w.proj', { 个数: S.projects.length })}</b><br><small>${esc(tr(p.name))} ${Math.round(pct(p.done, p.need))}%</small></div></div>`); }
  return `<footer class="bottom"><div class="widgets">${items.join('')}</div><div class="ticker panel">${[V.actionLine?.month === S.t && V.actionLine.text, ...S.log.slice(0, 3).map(l => rivalLogText(S, l))].filter(Boolean).slice(0, 3).map(text => `<span>${esc(text)}</span>`).join('')}</div></footer>`;
}
const chipsHTML = cs => (cs || []).map(c => `<span class="chg ${c.good == null ? '' : c.good ? 'good' : 'bad'}">${esc(c.name)} ${esc(c.v)}</span>`).join('');
function toastHTML() {
  const t = V.toast;
  if (t?.compact) {
    const next = t.looks ? nextHTML(t.looks) : '';
    return t.chips?.length || next ? `<div class="toast change-notice ${t.looks ? 'low' : ''} panel" role="status">${chipsHTML(t.chips)}${next}</div>` : '';
  }
  return t ? `<div class="toast panel" data-a="toast">${t.ok != null ? `<span class="${t.ok ? 'ok' : 'no'}">${t.ok ? uh('ui.toast.ok') : uh('ui.toast.fail')}　</span>` : ''}${nl(t.text)}<div>${chipsHTML(t.chips)}</div></div>` : '';
}
// ───────── 操作的即时结果 ─────────
const flow = r => `<span class="flow ${r.good == null ? '' : r.good ? 'good' : 'bad'}"><s>${esc(r.from)}</s> → <b>${esc(r.to)}</b></span>`;
const nextHTML = ({ a, b }) => {
  const rows = nextRows(S, a, b);
  return rows.length ? `<div class="after"><small>${uh('impact.next')}</small>${rows.map(r => `<span>${esc(r.name)} ${flow(r)}</span>`).join('')}</div>` : '';
};
const teaching = () => !!(S?.tut?.on);
// 点之前先看：这个按钮点下去会怎样。悬停时冒在旁边，教学里直接写在老周那句话下面
const gpuStep = () => Math.max(P['ui.gpuStepMin'], Math.round(G.quota(S) * P['ui.gpuStep']));
const gpuTo = k => (k === 'max' ? G.quota(S) : k === 'min' ? 0 : S.gpu + (k === '+' ? gpuStep() : -gpuStep()));
function foresee(target) {
  const [cmd, x, y] = target.split(':');
  const act = { act: s => (A.ACT[x].check ? null : A.perform(s, x)), hire: s => A.hire(s, x), gpu: s => { A.setGpu(s, gpuTo(x)); return {}; }, pol: s => { A.setPolicy(s, x, y); return {}; } }[cmd];
  const p = act && x && preview(S, act);
  if (!p) return '';
  const rows = [...statRows(S, p.a, p.b).filter(taught).filter(c => c.k !== 'cash' && c.k !== 'staff'), ...nextRows(S, p.a, p.b)];
  return rows.length ? `<div class="after"><small>${uh('impact.if')}</small>${rows.map(r => `<span>${esc(r.name)} ${flow(r)}</span>`).join('')}</div>` : '';
}
function showForesee(el) {
  ui.querySelector('.foresee')?.remove();
  if (!el || V.screen !== 'play' || V.dlg || V.wait || V.pop || V.settings || V.slots || !S || S.over) return;
  if (cardNow() === 'tip' && currentTip(S).hl === el.dataset.a) return;                 // 老周那句话下面已经写着了
  const html = foresee(el.dataset.a), z = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--z')) || 1, panel = el.closest('.left');
  if (!html || !panel) return;
  const r = el.getBoundingClientRect(), below = ui.querySelector('.focus-stack')?.getBoundingClientRect().bottom || 0;       // 别盖住中间的卡片
  const x = Math.round((panel.getBoundingClientRect().right + 12) / z);
  ui.insertAdjacentHTML('beforeend', `<div class="foresee panel" style="left:${x}px;top:${Math.round(G.clamp(Math.max(r.top, below + 8) / z, 92, innerHeight / z - 150))}px">${html}</div>`);
}
// 教学期间的一张结果卡：改了什么（前 → 后）、这个数有什么用、下个月会怎样、老周的点评。留到玩家点「知道了」为止
function impactHTML() {
  const c = V.impact, rows = statRows(S, c.a, c.b).filter(taught), said = afterText(S, c.lesson), note = c.note?.();
  return `<section class="impact panel" role="status"><h3>${uh('impact.h', { 行动: esc(c.name()) })}</h3>
    ${rows.map(r => `<div class="ir"><b>${esc(r.name)}</b>${flow(r)}<small>${esc(r.why)}</small></div>`).join('')}
    ${note ? `<p>${esc(note)}</p>` : ''}${nextHTML(c)}
    <footer>${said ? `<span class="tface">${uh('ui.tutor.face')}</span><p>${esc(said)}</p>` : '<p></p>'}<button class="btn go sm" data-a="card">${uh('ui.tutor.ok')}</button></footer></section>`;
}
// 教学期间每个月结束后的回顾：钱、用户、体验各变成多少，其中多少是这个月的操作换来的
function recapHTML() {
  const r = V.recap, cs = r.cs, rows = statRows(S, r.a, r.b).filter(c => RECAP.includes(c.k) && taught(c)).sort((x, y) => RECAP.indexOf(x.k) - RECAP.indexOf(y.k));
  const top = ['salary', 'rent', 'gpu', 'api', 'misc'].sort((x, y) => cs[y] - cs[x])[0], NAME = { salary: 'ui.fin.salary', rent: 'ui.fin.rent', gpu: 'ui.fin.gpu', api: 'ui.fin.upstream', misc: 'ui.fin.misc' };
  const why = c => (c.k === 'cash' ? uh('recap.cash', { 收入: G.money(S, r.rev), 支出: G.money(S, r.cost), 大头: uh(NAME[top]), 金额: G.money(S, cs[top]) })
    : c.k === 'users' && r.mine > 0.005 ? uh('recap.mine', { 人数: people(r.mine) })
    : c.k === 'hype' && !c.good ? uh('recap.hype') : esc(c.why));
  return `<section class="impact recap panel" role="status"><h3>${uh('recap.h', { 日期: G.dateStr(r.t) })}</h3>
    ${rows.map(c => `<div class="ir"><b>${esc(c.name)}</b>${flow(c)}<small>${why(c)}</small></div>`).join('')}
    ${r.feat ? `<p>${uh('ui.month.feat', { 图标: r.feat.icon, 功能: r.feat.name })}</p>` : ''}
    <footer><p></p><button class="btn go sm" data-a="card">${uh('recap.go')}</button></footer></section>`;
}
// 还没教到的数先不提
const taught = c => (!GAUGES.has(c.k) || gaugeOpen(S, c.k)) && (c.k !== 'tech' || isOpen(S, 'model'));
const RECAP = ['users', 'cash', 'quality', 'tech', 'hype', 'rep', 'morale'], GAUGES = new Set(['hype', 'rep', 'morale', 'reg', 'bubble', 'dirt']);
// 一次只摆一张卡：上月回顾 → 刚才那一下的结果 → 老周的下一课 → 本月要事
const cardNow = () => (!teaching() || V.dlg || V.wait ? null : V.recap ? 'recap' : V.impact ? 'impact' : currentTip(S) ? 'tip' : null);
function stackHTML() {
  const card = cardNow();
  return card === 'recap' ? recapHTML() : card === 'impact' ? impactHTML() : card === 'tip' ? tutorHTML() : tutorHTML() + alertsHTML();
}
// 顶栏、仪表、底栏上变了的数字旁边挂一个 +N，告诉玩家往哪看
function markChanges() {
  const card = cardNow(), c = card === 'recap' ? V.recap : card === 'impact' ? V.impact : null;
  if (!c) return;
  for (const r of G.statDiff(S, c.a.stats, c.b.stats)) {
    const el = ui.querySelector(`[data-k="${r.k}"]`);
    if (el) { el.classList.add('changed'); el.insertAdjacentHTML('beforeend', `<i class="delta ${r.good == null ? '' : r.good ? 'good' : 'bad'}">${esc(r.v)}</i>`); }
  }
}
// 玩家的操作有了结果。target 是这个操作的 data-a；教学里出结果卡，平时出一条短提示
function showImpact(target, a, name, { result = {}, note, silent, b = look(S) } = {}) {
  const lesson = result.ok === false || result.err ? null : learn(S, target), mine = V.mine?.t === S.t ? V.mine : (V.mine = { t: S.t, users: 0, now: 0 });
  mine.now += b.users - a.users; mine.users += b.users - a.users + b.next.grow - a.next.grow;     // now = 当场就到的（买量）；users 再加上月底因此多来的
  V.recap = null;
  if (S.tut?.on) {
    // 连着点几下租卡：还是同一张卡，从第一下之前算起
    const prev = V.impact?.t === S.t && V.impact.target === target ? V.impact : null;
    V.impact = { t: S.t, target, a: prev && target.startsWith('gpu') ? prev.a : a, b, name, note, lesson: lesson || (prev?.lesson ?? null) };
    const c = V.impact;                                                       // 加了又退回原样：没什么可说的，收起来
    if (!c.lesson && !note && !statRows(S, c.a, b).some(taught) && !nextRows(S, c.a, b).length) V.impact = null;
    clearTimeout(toastTimer); V.toast = null;
  } else if (!silent) toast({ chips: G.statDiff(S, a.stats, b.stats), looks: { a, b }, compact: true });
}
// P 社式事件窗：顶部插画 + 正文 + 选项（悬停看效果）
const tipLines = ls => ls.map(([t, good]) => `<span class="${good == null ? '' : good ? 'good' : 'bad'}">${esc(t)}</span>`).join('');
function tipHTML(tip) {
  if (!tip) return '';
  if (tip.fx) return tip.fx.length ? `<span class="tip"><u>${uh('ui.tip.fx')}</u>${tipLines(tip.fx)}</span>` : '';
  const none = `<span>${uh('ui.tip.nothing')}</span>`;
  return tip.ok.length || tip.fail.length ? `<span class="tip"><u>${uh('ui.ok')}</u>${tipLines(tip.ok) || none}<u>${uh('ui.fail')}</u>${tipLines(tip.fail) || none}</span>` : '';
}
function modal() {
  if (!V.dlg) return '';
  const view = V.dlg.local ? null : V.dialogView?.read(), d = view?.dialog || V.dlg, result = view?.result || V.res;
  const C = CAT[d.cat] || CAT.sys, ch = d.chain && chainInfo(d.chain), img = d.art ? artURL(d.art) : '';
  const bar = `<div class="pdx-bar">${langButton()}<span class="tag" style="--c:${C.color}">${C.name}</span>${ch ? `<span class="tag chain">${uh('ui.dlg.chain', { 图标: ch.icon, 链: ch.title })}</span>` : ''}${d.closable && !V.res ? '<button class="x" data-a="dlg:close">✕</button>' : ''}</div>`;
  const ttl = `<h2${img ? '' : ' class="pdx-title"'}><i>${d.icon || ''}</i>${esc(d.title)}</h2>`;
  const head = bar + (img ? `<div class="pdx-art" style="background-image:url('${img}')">${d.portrait ? personPicture(d.portrait, 'biz', 118, 'art') : ''}${ttl}</div>` : ttl) + ideoStrip(d);
  if (V.res) {
    const fx = (result.chips || []).map(c => `<span class="fxl ${c.good == null ? '' : c.good ? 'good' : 'bad'}">${esc(c.name)} ${esc(c.v)}</span>`).join('');
    return `<div class="veil"><div class="pdx">${head}<div class="pdx-text">${V.res.ok != null ? `<span class="stamp ${V.res.ok ? 'ok' : 'no'}">${V.res.ok ? uh('ui.ok') : uh('ui.fail')}</span>` : ''}${nl(result.text)}</div>${fx ? `<div class="pdx-fx">${fx}</div>` : ''}${V.resLooks ? nextHTML(V.resLooks) : ''}<div class="pdx-opts"><button class="opt go" data-a="res">${uh('ui.dlg.continue')}</button></div></div></div>`;
  }
  const opts = d.options.map((o, i) => (d.kind === 'cards'
    ? `<button class="pcard r${o.card.r || 1}" data-a="dlg:${i}"><span class="pi">${o.card.icon}</span><b>${esc(o.card.name)}</b><small>${nl(o.card.desc)}</small></button>`
    : `<button class="opt" data-a="dlg:${i}" ${o.disabled ? 'disabled' : ''}><span class="ol"><b>${o.side ? `<i class="side ${o.side}">${IDEO.sideTag(S)[o.side]}</i>` : ''}${esc(o.label)}</b>${o.hint || o.why ? `<small>${esc(o.disabled && o.why ? o.why : o.hint)}</small>` : ''}</span>${o.chk ? `<i class="chk">${o.chk}</i>` : ''}${o.disabled ? '' : tipHTML(o.tip)}</button>`)).join('');
  return `<div class="veil"><div class="pdx ${d.kind === 'cards' ? 'wide' : ''}">${head}<div class="pdx-text">${nl(d.text)}</div><div class="${d.kind === 'cards' ? 'pcards' : 'pdx-opts'}">${opts}</div></div></div>`;
}
function endingPrelude() {
  const card = endingCard(S);
  return `<section class="endc panel ending-prelude"><small>${esc(playerName(S, 'coName'))} · ${esc(G.dateStr(Math.min(S.t, MONTHS)))}</small>
    <h1>${esc(card.title)}</h1><p class="etext">${esc(card.intro)}</p>
    ${card.choice ? `<p><b>${esc(card.choice)}</b></p>` : ''}
    <ul>${card.history.map(line => '<li>'+esc(line)+'</li>').join('')}</ul>
    <div class="tbtns row">${langButton()}<button class="btn big go" data-a="finishEnding">${uh('ui.dlg.continue')}</button></div></section>`;
}
function endScreen() {
  const o = S.over, E = ENDINGS[o.id], R = V.summary, t = Math.min(o.t, MONTHS), img = artURL(ENDING_ART[o.id]);
  const stats = [['alive', uh('ui.end.months', { 月数: t })], ['val', G.money(S, o.val)], ['equity', S.equity.toFixed(0) + '%'], ['users', G.fmtUsers(S.stats.maxUsers)], ['raised', G.money(S, S.stats.raised)], ['events', S.stats.events], ['perks', S.perks.length], ['exposed', Math.round(S.exposed)]].map(([k, v]) => [uh('ui.end.' + k), v]);
  return `<section class="endc panel ${E.good ? 'good' : 'bad'}">${img ? `<div class="endart" style="background-image:url('${img}')"></div>` : ''}<div class="eicon">${E.icon}</div><small>${uh('ui.end.sub', { 公司: esc(playerName(S, 'coName')), 日期: G.dateStr(t) })}</small><h1>${E.name}</h1><p class="etext">${nl(G.fmt(S, E.text).replace('{pay}', G.money(S, o.pay || 0)))}</p>
  <div class="estats">${stats.map(([k, v]) => `<div><small>${k}</small><b>${v}</b></div>`).join('')}</div>
  <div class="escore">${uh('ui.end.score', { 得分: `<b>${R.score}</b>`, 人脉点: `<b>+${R.points}</b>` })}${R.newEnd ? `　<i>${uh('ui.end.new')}</i>` : ''}</div>
  ${R.newAch.length ? `<div class="each">${R.newAch.map(a => `<span title="${esc(ACHIEVEMENTS[a].desc)}">${ACHIEVEMENTS[a].icon} ${ACHIEVEMENTS[a].name}</span>`).join('')}</div>` : ''}
  <div class="tbtns row">${langButton()}<button class="btn big go" data-a="new">${uh('ui.end.again')}</button><button class="btn" data-a="meta">${uh('ui.meta.h')}</button><button class="btn ghost" data-a="back">${uh('ui.end.title')}</button></div></section>`;
}

// ───────── 设置、配乐、环境声 ─────────

const fpsText = () => { const s = office?.stats; return s ? `${Math.round(s.fps)} FPS · ${s.gpu ? s.gpu.toFixed(1) : '—'} ms` : ''; };
const perfText = () => { const s = office?.stats; return s ? ut('ui.set.perf', { 帧: Math.round(s.fps), 毫秒: s.gpu ? s.gpu.toFixed(1) : '—', 绘制: s.calls }) : ''; };
function settingsHTML() {
  const q = office?.quality?.(), vol = audio.getState().volume, p = x => Math.round((x ?? 0) * 100);
  // 画质：七档从「手机」到「极致」，下面写着这一档开了什么、内部按多大分辨率渲染；再往下是渲染精度和帧率上限
  const lv = q?.levels.find(l => l.id === q.q), fpsOn = q && (q.fps == null ? 'auto' : String(q.fps));
  const gfx = q ? `<h4>${uh('ui.set.gfx')}</h4><div class="seg tiers">${q.levels.map(l => `<button class="${q.q === l.id ? 'on' : ''}" data-a="gfx:${l.id}" title="${esc(l.desc || '')}">${l.name}</button>`).join('')}</div>
  <p class="note tierdesc"><b>${esc(lv?.name || '')}</b>　${esc(lv?.desc || '')}${q.res ? `<br>${uh('ui.set.res', { 宽: q.res[0], 高: q.res[1] })}` : ''}</p>
  <div class="set-row scalerow"><span>${uh('ui.set.scale')}</span><input type="range" min="50" max="150" step="10" value="${Math.round((q.scale || 1) * 100)}" data-s="scale"><b>${Math.round((q.scale || 1) * 100)}%</b></div>
  <div class="set-row fpsrow"><span>${uh('ui.set.fps')}</span><div class="seg">${[['auto', uh('ui.set.fps.auto')], ['30', '30'], ['60', '60'], ['0', uh('ui.set.fps.none')]].map(([v, n]) => `<button class="${fpsOn === v ? 'on' : ''}" data-a="fpscap:${v}">${n}</button>`).join('')}</div></div>
  <label class="chk"><input type="checkbox" data-s="auto" ${q.auto ? 'checked' : ''}> ${uh('ui.set.auto')}</label><p class="note" data-live="perf">${perfText()}</p>
  <p class="note">${uh('ui.set.gpu', { 显卡: `<b>${esc(q.gpu || ut('ui.set.gpu.unknown'))}</b>`, 类型: q.phone ? uh('ui.set.gpu.phone') : q.tablet ? uh('ui.set.gpu.tablet') : q.igpu ? uh('ui.set.gpu.igpu') : '' })}</p>${q.igpu ? `<p class="note warn">${uh('ui.set.igpu', { 建议: uh('ui.gpuTip') })}</p>` : ''}${q.phone ? `<p class="note">${uh('ui.set.phone')}</p>` : ''}${q.q === 'max' ? `<p class="note">${uh('ui.set.max')}</p>` : ''}` : `<p class="note">${uh('ui.set.no3d')}</p>`;
  const row = (k, n) => `<div class="set-row"><span>${n}</span><input type="range" min="0" max="100" value="${p(vol[k])}" data-s="vol:${k}"><b>${p(vol[k])}</b></div>`;
  return `<div class="veil"><section class="settings panel"><h2>${icon('settings', 20)} ${uh('ui.set.h')}</h2><div class="set-row"><span>${tr('语言')}</span>${langButton()}</div>${gfx}
  <h4>${uh('ui.set.sound')}</h4>${row('master', uh('ui.set.vol.master'))}${row('music', uh('ui.set.vol.music'))}${row('sfx', uh('ui.set.vol.sfx'))}${row('amb', uh('ui.set.vol.amb'))}
  <label class="chk"><input type="checkbox" data-s="mute" ${muted ? 'checked' : ''}> ${uh('ui.set.mute')}</label>
  <h4>${uh('ui.set.display')}</h4><label class="chk"><input type="checkbox" data-s="hints" ${V.hintsOff ? '' : 'checked'}> ${uh('focus.setting')}</label><label class="chk"><input type="checkbox" data-s="fps" ${V.fps ? 'checked' : ''}> ${uh('ui.set.showFps')}</label>
  <label class="chk"><input type="checkbox" data-s="themefx" ${V.themeFxOff ? '' : 'checked'}> ${uh('ui.set.themefx')}</label>
  <div class="row"><button class="btn go" data-a="settings:close">${uh('ui.set.done')}</button></div></section></div>`;
}
function setting(s, el) {
  if (s === 'auto') { const q = office?.quality?.(); if (q) office.setQuality(q.q, el.checked); }
  else if (s === 'mute') setMuted(el.checked);
  else if (s === 'scale') {                                                   // 渲染精度：拖的时候只改数字，停手 0.3 秒再真正换分辨率
    if (el.nextElementSibling) el.nextElementSibling.textContent = el.value + '%';
    clearTimeout(scaleTimer); scaleTimer = setTimeout(() => { office?.setScale?.(+el.value / 100); render(); }, 300);
  }
  else if (s === 'hints') { V.hintsOff = !el.checked; try { localStorage.setItem('ldt_monthlyFocus', V.hintsOff ? '0' : '1'); } catch { /* 存不了就算了 */ } render(); }
  else if (s === 'fps') { V.fps = el.checked; try { localStorage.setItem('ldt_fps', V.fps ? '1' : '0'); } catch { /* 存不了就算了 */ } render(); }
  else if (s === 'themefx') { V.themeFxOff = !el.checked; if (V.themeFxOff) stopThemeFx(); syncScene(); try { localStorage.setItem('ldt_themefx', el.checked ? '1' : '0'); } catch { /* 存不了就算了 */ } }
  else if (s.startsWith('vol:')) {
    audio.setVolume({ [s.slice(4)]: +el.value / 100 }); if (el.nextElementSibling) el.nextElementSibling.textContent = el.value;
    try { localStorage.setItem('ldt_audio_v1', JSON.stringify(audio.getState().volume)); } catch { /* 存不了就算了 */ }
  }
}
// 配乐跟着局势走：开局平静，缺钱紧张，快破产或者黑料要爆了就是危机；结局分胜负
// ───────── 意识形态主题、危机时刻 ─────────
const THEME_FX = { soviet: ['burn', 'burn'], rose: ['bloom', 'bloom'], cold: ['frost', 'freeze'] };   // 主题 → [过场动画, 音效]
function themeWanted() {
  if (!S || !(V.screen === 'play' || V.screen === 'end')) return '';
  const r = S.ideo?.result;
  return r === 'red' ? (IDEO.verOf(S) === 'us' ? 'rose' : 'soviet') : r === 'cap' ? 'cold' : '';
}
let crisisEl = null;
// 危机等级：0 平安；1 紧张；2 危急。快没钱、经侦要上门、监管要动手、董事会要政变、路线之争的股权守不住、反共压力爆表……
function crisisNow() {
  if (!S || S.over || V.screen !== 'play') return 0;
  const rw = G.runway(S), I = S.ideo;
  // 经侦只上门一次：已经上过门，或者保险柜里没有涉嫌违法的黑料了，曝光量再高也不算危险（它只增不减）。
  // 离 40 很近只算紧张；这个月真有不小的概率爆出违法黑料（≥ 8%）才算危急，不然爱走黑箱的玩家会被红光闪上好几年
  const isCrime = d => DIRT[d.type]?.crime, crime = !S.flags.probe && S.dirt.some(isCrime) ? S.exposedCrime : 0;
  // 监管：重锤砸下来以后冷却 10 个月，这期间压力再高也不会再砸
  const reg = S.cd.crack ? 0 : S.reg;
  let lv = 0;
  const at = (l, hit) => { if (hit && l > lv) lv = l; };
  at(2, rw < P['crisis.runwayBad']); at(1, rw < P['crisis.runway']);
  at(2, crime >= P['crisis.crimeBad'] && G.leakRisk(S, isCrime) >= P['advice.dirt.risk']); at(1, crime >= P['advice.crime.from']);
  at(2, reg >= P['crisis.regBad']); at(1, reg >= P['crisis.reg']);
  at(2, S.stage >= P['coup.stage'] && !S.cd.coup && S.equity < P['coup.equity'] && (S.rep < P['coup.rep'] || S.morale < P['coup.morale'] || S.exposed >= P['coup.exposed']));   // 这个月董事会可能政变
  at(1, S.morale < P['crisis.morale']); at(1, G.leakRisk(S) >= P['advice.dirt.bad']); at(1, S.outage > P['crisis.outage']);                                // 黑料：月底爆料概率 ≥ 20%（和行动提示变红同一条线）
  at(2, !!I?.on && I.n >= P['crisis.ideoLate'] && S.equity < IDEO.IDEO_EQUITY); at(1, !!I?.on && S.equity < IDEO.IDEO_EQUITY + P['crisis.ideoMargin']);   // 路线之争：股权守不住，最后三级转危急
  at(1, IDEO.hasHeat(I?.v) && (I.on || I.result === 'red') && I.heat >= P['crisis.heat']);
  return lv;
}
function moodOf() {
  if (V.screen === 'title' || V.screen === 'wizard' || V.screen === 'meta' || !S) return 'title';
  if (V.screen === 'end' && S.over) return ENDINGS[S.over.id].good ? 'triumph' : 'defeat';
  const rw = G.runway(S);
  const lv = crisisNow();                                                  // 危急 → 危机配乐；紧张 → 紧张配乐
  if (lv >= 2) return 'crisis';
  if (lv === 1 || rw < P['crisis.tenseRunway'] || S.reg >= P['reg.high']) return 'tense';
  const hot = S.sprint || (S.ownModel && S.furnace?.on && S.gpu > G.inferNeed(S));
  return hot && S.t % 4 < 2 ? 'focus' : 'calm';
}
// 环境声：城市底噪、办公室人声、炉火、机房风扇、雨……跟着画面里的昼夜和天气走
function sceneAudio() {
  const env = office?.env || {}, night = env.night ?? 0, rain = env.rain ?? 0;
  if (S && ['play', 'prelude', 'end'].includes(V.screen)) {
    const free = Math.max(0, S.gpu - G.inferNeed(S));
    return { mode: V.screen, region: S.co.region, night, rain, staff: S.staff.length, month: ((S.t - 1) % 12 + 12) % 12, alert: crisisNow() >= 2,
      heat: S.ownModel && S.furnace?.on && free > 0 ? G.clamp(0.25 + free / Math.max(1, G.quota(S)) * 0.75, 0, 1) : 0, racks: S.ownModel ? G.clamp(Math.ceil(Math.log2(S.gpu / 8 + 1)), 0, 12) : 0 };
  }
  return { mode: 'title', region: V.W?.region || 'bay', night, rain, staff: V.screen === 'wizard' ? 0 : 7, month: 9, alert: false, heat: 0.7, racks: 4 };
}

// ───────── 渲染与场景同步 ─────────
// 学长老周的教学卡片：当前这一步讲什么
function tutorHTML() {
  const tip = S && !S.over && !V.dlg && !V.wait ? currentTip(S) : null;
  return tip ? `<div class="tutor panel"><span class="tface">${uh('ui.tutor.face')}</span><div><b>${uh('ui.tutor.h', { 标题: tip.title })}</b><p>${esc(tip.text)}</p>${tip.hl ? foresee(tip.hl) : ''}</div><button class="btn sm" data-a="tip">${uh('ui.tutor.ok')}</button></div>` : '';
}
const focusVisible = () => S && !S.over && (S.tut?.on || !V.hintsOff);
function hintsNow() {
  const card = focusVisible() && monthlyFocus(S);
  return card ? [card] : [];
}
function alertsHTML() {
  if (!focusVisible() || V.dlg || V.wait) return '';
  const h = V.hints[0];
  return `<section class="focus-card panel"><small>${uh('focus.heading')}</small>
    ${h ? `<b>${esc(h.title)}</b><p>${esc(h.text)}</p><div>
      <button class="btn go sm" data-a="hint:${h.id}">${uh('focus.go')}</button>
      <button class="btn sm" data-a="hintx:${h.id}">${uh('focus.ignore')}</button></div>` : `<b>${uh(S.tut?.on ? 'focus.mentorEmpty' : 'focus.empty')}</b>`}
    </section>`;
}
function reminderPrompt() {
  const choose = off => {
    V.hintsOff = off;
    delete S.tut.focusPrompt;
    try { localStorage.setItem('ldt_monthlyFocus', off ? '0' : '1'); localStorage.setItem('ldt_focusAsked', '1'); } catch {}
    saveAuto();
    render();
  };
  V.reopen = reminderPrompt;
  localDialog(ut('focus.setting'), ut('focus.ask'), ut('ui.next.icon'), [
    { label: ut('focus.keep'), fn: () => choose(false) },
    { label: ut('focus.off'), fn: () => choose(true) },
  ], false);
}
// 记下每条提示第一次露面的时间：新冒出来的闪一下，并轻轻响一声（刚进游戏那一批不响）
function trackHints() {
  const now = performance.now(), seen = V.hintSeen, ids = new Set(V.hints.map(h => h.id));
  let fresh = false;
  for (const id of ids) if (!(id in seen)) { seen[id] = now; fresh = true; }
  for (const id in seen) if (!ids.has(id)) delete seen[id];
  if (fresh && V.hintsReady) sfx('notify');
  V.hintsReady = true;
}
// 切到对应页签，把要点的那个按钮闪几下
function flash(sel) {
  V.flash = sel ? { sel, until: performance.now() + 2600, scroll: true } : null;
  render();
  clearTimeout(flashTimer);
  if (sel) flashTimer = setTimeout(() => { V.flash = null; ui.querySelector(`[data-a="${sel}"]`)?.classList.remove('hl'); }, 2600);
}
// 点员工或候选人时冒出来的气泡：头像 + 他能带来什么
function popHTML() {
  const p = V.pop, e = p && (S.staff.find(x => x.uid === p.uid) || S.cands.find(x => x.uid === p.uid));
  if (!e) return '';
  const hired = S.staff.includes(e), im = G.staffImpact(S, e);
  return `<div class="pop panel" style="top:${p.top}px;${p.side}:${p.x}px">
  <div class="poph">${personPicture(e.uid, e.role, 76)}<div><b>${esc(e.name)}</b><small>${uh('ui.pop.role', { 图标: ROLES[e.role].icon, 岗位: ROLES[e.role].name, 能力: e.skill })}</small>${skillDots(e.skill)}</div></div>
  <h5>${hired ? uh('ui.pop.now') : uh('ui.pop.would')}</h5><ul>${im.lines.map(l => `<li>${esc(l)}</li>`).join('')}</ul>
  ${im.quirk ? `<p class="pq">${esc(im.quirk)}</p>` : ''}<p class="ps">${hired ? uh('ui.pop.pay.hired', { 月薪: G.money(S, im.salary), 日期: G.dateStr(e.since) }) : uh('ui.pop.pay.cand', { 月薪: G.money(S, im.salary) })}</p></div>`;
}
function render() {
  if (V.slots) return V.slots.draw();
  const keep = [...ui.querySelectorAll('[data-sc]')].map(e => [e.dataset.sc, e.scrollTop]);
  if (V.screen === 'play' && S && !S.over) {                                // 教学：检查有没有新系统该开放了，并顺手切到相关页签
    advanceTutorial(S);
    if (S.tut?.focusPrompt && !V.dlg && !V.wait && !V.res) return reminderPrompt();
    const tip = currentTip(S);
    if (tip && cardNow() === 'tip' && tip.key !== V.tipKey) { V.tipKey = tip.key; if (tip.go?.ltab) V.ltab = tip.go.ltab; if (tip.go?.rtab) V.rtab = tip.go.rtab; }
  }
  V.hints = V.screen === 'play' ? hintsNow() : [];
  V.recActs = new Set(V.hints.filter(h => h.act && !h.later).map(h => h.act));
  if (V.screen === 'play' && !V.dlg && !V.wait) trackHints();
  // 走完路线之争整套界面换装：深圳红色 → 苏联风（烧开），湾区共享繁荣 → 社区合作社风（长出来），两地的资本结局 → 冷色科技风（扫过去）。
  // 刚走完的时候等结局窗弹出来再换，放一段过场；读档、开新局、回标题直接换
  const want = themeWanted();
  if (want !== V.theme && (V.theme === undefined || !V.res)) {
    if (V.theme !== undefined && want && V.screen === 'play' && (V.themeFxOff || playThemeFx(THEME_FX[want][0], ui))) sfx(THEME_FX[want][1]);
    V.theme = want;
  }
  for (const th of Object.keys(THEME_FX)) ui.classList.toggle(th, V.theme === th);
  audio.setFlavor(V.theme);
  // 危机时刻：屏幕边缘的光跟着跳；刚进入危急状态时拉一声警报
  const lv = crisisNow();
  if (crisisEl) crisisEl.className = `crisis-edge${lv ? ' lv' + lv : ''}${V.theme ? ' ' + V.theme : ''}`;
  if (lv >= 2 && (V.crisis || 0) < 2) sfx('alarm');
  V.crisis = lv;
  ui.innerHTML = richMarks(V.screen === 'title' ? title() : V.screen === 'wizard' ? wizard() : V.screen === 'meta' ? metaScreen()
    : V.screen === 'settlementError' ? `<section class="endc panel"><h1>${esc(ENDINGS[S.over.id].name)}</h1><p>${esc(V.settlementError)}</p><button class="btn" data-a="retryEnding">${uh('ui.dlg.continue')}</button></section>`
    : V.screen === 'play' ? topbar() + emblemHTML() + leftPanel() + rightPanel() + bottom() + liftHTML() + '<div class="focus-stack">' + stackHTML() + '</div>' + toastHTML() + popHTML() + modal() + diplomacyModalHTML()
      : topbar() + '<div class="dim"></div>' + (V.screen === 'prelude' ? endingPrelude() : endScreen()));
  if (V.autoProblem && V.screen === 'play') ui.insertAdjacentHTML('beforeend',`<small class="slot-warning">${uh('slots.protected')}</small>`);
  if (['play','end','prelude'].includes(V.screen) && !V.settings)
    ui.insertAdjacentHTML('beforeend', `<button class="btn sm slot-entry" data-a="slots">${uh('slots.title')}</button>`);
  if (V.settings) ui.insertAdjacentHTML('beforeend', settingsHTML());
  if (V.fps && V.screen === 'play') ui.insertAdjacentHTML('beforeend', `<div class="fps">${fpsText()}</div>`);
  audio.setMusic(moodOf());
  for (const [k, v] of keep) { const e = ui.querySelector(`[data-sc="${k}"]`); if (e) e.scrollTop = v; }
  if (V.screen === 'play' && S && !S.over && teaching() && !V.dlg) {
    const card = cardNow(), hl = card === 'tip' ? currentTip(S).hl : !card && !V.hints.length ? 'next' : null;     // 手头没事了：指一指「下个月」
    if (hl) ui.querySelector(hl.endsWith(':') ? `[data-a^="${hl}"]:not([disabled])` : `[data-a="${hl}"]`)?.classList.add('hl');
    markChanges();
  }
  if (V.flash && V.screen === 'play' && performance.now() < V.flash.until) {     // 行动提示点过来的：闪几下，必要时滚到看得见
    const el = ui.querySelector(`[data-a="${V.flash.sel}"]`);
    if (el) { el.classList.add('hl'); if (V.flash.scroll) { V.flash.scroll = false; el.scrollIntoView({ block: 'nearest' }); } }
  }
  syncScene();
}
function syncScene() {
  if (!office) return;
  const rect = s => ui.querySelector(s)?.getBoundingClientRect();
  if (S && ['play', 'prelude', 'end'].includes(V.screen)) {
    office.sync({
      mode: V.screen === 'end' ? 'end' : 'play', t: S.t, region: S.co.region, level: S.co.office, sign: playerName(S, 'coName'),
      logo: S.co.logo ? logoDataURL(S.co.logo, S.co.brand) : undefined, brand: S.co.brand, founder: { outfit: S.founder.outfit || 'turtleneck' },
      staff: S.staff.map(e => ({ id: e.uid, role: e.role, mood: G.clamp(S.morale + (parseInt(e.uid.slice(1), 10) * 7) % 21 - 10, 0, 100), since: e.since ?? 1, quirk: e.quirk || '' })),
      racks: previewRacks ?? (S.ownModel ? G.clamp(Math.ceil(Math.log2(S.gpu / 8 + 1)), 0, 12) : 0),
      motion: !V.themeFxOff && !reducedMotion?.matches, onRackImpact, session: sceneSession,
      furnace: S.ownModel ? { heat: S.over?.id?.startsWith('agi_') ? 1 : G.clamp(G.myCap(S) / AGI_CAP, 0, 1) } : null,
      night: String(S.policies.work) === '996', alert: crisisNow() >= 2, floor: floorNow(), bci: !!S.flags.bci_ok,
      district: S.founder.traits.find(id => id.startsWith('d_')), own: !!S.ownModel, track: S.co.track,   // 开局的差异：落脚点决定起步的房子和街区，套壳派没有训练集群，产品赛道有各自的摆设
    });
    const L = rect('.left'), R = rect('.right'), T = rect('.top'), B = rect('.bottom');
    office.setInsets(V.screen === 'play' && L ? { left: L.right + 8, right: R ? innerWidth - R.left + 8 : 16, top: T.bottom + 8, bottom: B ? innerHeight - B.top + 8 : 16 } : { left: 0, right: 0, top: 0, bottom: 0 });
  } else {
    const W = V.screen === 'wizard' ? V.W : null, box = rect('.wizard') || rect('.title');
    office.sync({
      mode: 'title', wizard: V.screen === 'wizard', region: W?.region || 'bay', level: W ? 1 : 3, sign: W && wizardName(W, 'coName') || ut('ui.title.name'),
      logo: W ? logoDataURL(W.logo, W.brand) : undefined, brand: W?.brand, founder: { outfit: W?.outfit || 'turtleneck' },
      staff: W ? [] : TITLE_STAFF, racks: W ? (W.route === 'model' ? 1 : 0) : 4, furnace: { heat: 0.7 }, night: false, alert: false,
      district: W?.district, own: !W || W.route === 'model', track: W?.track,                                  // 建角时选什么，背景里的房子就跟着换
    });
    office.setInsets({ left: box ? box.right + 8 : 0, right: 0, top: 0, bottom: 0 });
  }
}
// 特效：多层楼里发布模型、训练崩溃时电梯自动去研究院；总览时彩蛋人物出场，先去老板那层
const playFx = () => {
  if (!S || !office) return;
  for (const [n, d] of S.fxq.splice(0)) {
    const p = plan(); let delay = 0;
    if (p && V.screen === 'play') {
      const want = n === 'release' || n === 'boom' ? floorRole(p, 'res') : n === 'cameo' && floorNow() < 0 ? bossFloor(p) : null;
      if (want != null && want !== V.floor) { goto(want); delay = (office.lift?.().eta || 0) * 1000; }
    }
    office.play(n, d);
    if (FX_SOUND[n]) { if (delay) setTimeout(() => sfx(FX_SOUND[n]), delay); else sfx(FX_SOUND[n]); }
  }
};
// ───────── 多层办公楼：右侧的电梯面板 ─────────
const plan = () => (S ? floorsOf(S.co.office) : null);
const floorRole = (p, role) => { const i = p.findIndex(f => f.includes(role)); return i >= 0 ? i : 0; };
const bossFloor = p => { const i = p.findIndex(f => f.includes('ceo')); return i >= 0 ? i : p.length - 1; };
const lcdText = (f, n) => (f < 0 || f >= n ? ut('ui.lift.lcd') : `${f + 1}F`);
// 现在看哪一层（-1 = 全楼）。刚搬进新楼先看全楼，之后记住上次看的
function floorNow() {
  if (!plan()) return 0;
  if (V.floorLv !== S.co.office) { V.floorLv = S.co.office; V.floor = -1; }
  return V.floor;
}
function liftHTML() {
  const p = plan();
  if (!p || V.screen !== 'play' || !office?.lift) return '';
  const cur = floorNow(), s = office.lift(), cnt = p.map(() => 0), boss = bossFloor(p);
  for (const e of S.staff) cnt[floorRole(p, e.role)]++;
  const arr = s.moving ? (s.dir > 0 ? 'up' : 'dn') : '', lcd = s.moving ? Math.round(s.pos) : cur;
  return `<div class="lift panel"><div class="lcd"><i class="arr ${arr}">${s.moving ? (s.dir > 0 ? '▲' : '▼') : '●'}</i><b data-live="lcd">${lcdText(lcd, p.length)}</b></div>
  <button class="lb all ${cur < 0 ? 'on' : ''}" data-a="floor:all" title="${uh('ui.lift.all.tip')}">${icon('building', 15)}<span>${uh('ui.lift.all')}</span></button>
  ${p.map((f, i) => `<button class="lb ${cur === i ? 'on' : ''}" data-a="floor:${i}" title="${uh('ui.lift.floor.tip', { 部门: f.map(d => DEPTS[d].name).join(ut('ui.sep')) })}"><b>${i + 1}F</b><span>${f.map(d => DEPTS[d].short).join('·')}</span><em>${i === boss ? '👑' : ''}${cnt[i] || ''}</em></button>`).reverse().join('')}</div>`;
}
// 坐电梯：显示屏跟着数楼层，到站「叮」一声
let liftRaf = 0;
function goto(n) {
  V.floor = n; syncScene();
  const s = office?.lift?.();
  if (s?.moving) { sfx('lift', { pitch: s.dir > 0 ? 2 : -3 }); liftLoop(); }
  render();
}
function liftLoop() {
  cancelAnimationFrame(liftRaf);
  const tick = () => {
    const s = office?.lift?.(); if (!s) return;
    const el = ui.querySelector('.lift [data-live="lcd"]'), ar = ui.querySelector('.lift .arr');
    if (el) el.textContent = lcdText(s.moving ? Math.round(s.pos) : s.open, s.N);
    if (ar) { ar.className = 'arr ' + (s.moving ? (s.dir > 0 ? 'up' : 'dn') : ''); ar.textContent = s.moving ? (s.dir > 0 ? '▲' : '▼') : '●'; }
    if (s.moving) { liftRaf = requestAnimationFrame(tick); return; }
    sfx('ding'); ui.querySelector('.lift')?.classList.add('arrived'); setTimeout(() => ui.querySelector('.lift')?.classList.remove('arrived'), 700);
  };
  liftRaf = requestAnimationFrame(tick);
}
function actionFeedback(result, target, a, name, note) {
  V.actionLine = { month: S.t, text: result.text || result.err || '' };
  if (a && !result.err) showImpact(target, a, name, { result, note });
  else toast({ ...result, compact: true });
}
function toast(t) {
  if (!t || (!t.text && !(t.chips || []).length && !t.looks)) return;
  V.toast = t; clearTimeout(toastTimer); if (t.ok == null) sfx('toast');
  toastTimer = setTimeout(() => { V.toast = null; ui.querySelector('.toast')?.remove(); }, t.looks ? 4500 : t.compact ? 2500 : 5200);
}

// ───────── 流程 ─────────
function openDialog(d) {
  V.res = V.resLooks = null;
  const snd = d.kind === 'cards' ? 'card' : 'open';
  if (d.delay) { const owner = S; V.dlg = null; V.wait = true; render(); setTimeout(() => { if (owner !== S) return; V.wait = false; V.dlg = d; sfx(snd); render(); }, d.delay); }
  else { V.dlg = d; sfx(snd); render(); }
}
// 把引擎里排队的对话框一个个放出来；放完就存档
function pump() {
  if (S.over) {
    V.dialogView = V.dlg = V.res = null;
    return enterEnding();
  }
  V.dialogView = S.q.length ? dialogView(S, G.nextDialog) : null;
  const d = V.dialogView ? V.dialogView.original : G.nextDialog(S);
  playFx();
  if (d) return openDialog(d);
  V.dlg = null; V.res = V.resLooks = null;
  if (V.pending?.done) { const p = V.pending; V.pending = null; showImpact(p.target, p.a, p.name, { result: p.result, note: p.note, b: p.b, silent: true }); }
  saveAuto();
  render();
}
const withMetaLock = fn => navigator.locks ? navigator.locks.request('ldt-meta', fn) : fn();
async function enterEnding() {
  const run = S;
  const settle = () => G.finalize(run, meta);
  try {
    V.summary = await withMetaLock(settle);
  } catch (error) {
    // Storage can become writable again (for example after freeing quota).
    V.screen = 'settlementError'; V.settlementError = error.message;
    render(); return;
  }
  V.screen = endingPhase(run);
  V.toast = null; sfx(ENDINGS[run.over.id].good ? 'good' : 'bad'); render();
}
function localDialog(title, text, icon, options, closable = true) { V.res = null; V.dlg = { kind: 'event', cat: 'sys', icon, title, text, options, closable, local: true }; render(); }
function nextMonth() {
  sfx('turn');
  const lesson = S.tut?.on, my = V.mine?.t === S.t ? V.mine : { users: 0, now: 0 }, mine = my.users;
  const a = look({ ...S, users: S.users - my.now });                             // 用户从月初算起：当场买来的也算这个月涨的，和「你的操作带来的」是同一段时间
  V.impact = V.recap = V.pending = null;
  G.endMonth(S);
  const feat = S.featDone?.t === S.t - 1 ? FEAT[S.featDone.id] : null;
  if (lesson && !S.over) V.recap = { t: S.t - 1, a, b: look(S), mine, feat, rev: S.last.rev, cost: S.last.cost, cs: S.last.cs };
  else if (!S.over) toast({ text: ut('ui.month.toast', { 日期: G.dateStr(S.t - 1), 收入: G.money(S, S.last.rev), 支出: G.money(S, S.last.cost), 净: G.money(S, S.last.net, true) }) + (feat ? '\n' + ut('ui.month.feat', { 图标: feat.icon, 功能: feat.name }) : '') });
  if (V.recap) { playFx(); saveAuto(); return render(); }                       // 先看上个月的结果，点「继续」再放这个月的事件
  pump();
}
const resetView = () => { V.impact = V.recap = V.pending = V.mine = V.resLooks = null; V.actionLine = null; V.focusAction = null; sceneSession++; previewRacks = null; V.theme = undefined; V.crisis = 0; V.summary = null; V.toast = null; V.pop = null; V.dip = null; V.tipKey = null; V.hintSeen = {}; V.floorLv = null; V.hintsReady = false; V.flash = null; };
function saveAuto() { V.autoProblem = !G.saveGame(S); }
function startGame(setup) { S = G.newGame(setup, meta); beginEndingJournal(S); saveAuto(); V.screen = 'play'; V.ltab = 'rd'; V.rtab = 'board'; resetView(); pump(); }

function resumeSlot(row) {
  const saved = G.openSlot(row);
  if (!saved) throw Error(row.status);
  const replay = row.info.resume && restoreDialog(saved,row.info.resume);
  V.slots = null; V.settings = false; V.wait = false; V.res = V.dlg = V.dialogView = null;
  S = replay?.state || saved; G.inheritSaveSource(S,saved);
  resetView(); V.screen = 'play';
  if (!S.endingJournal && row.legacy) beginEndingJournal(S);
  if (row.info.notice && !replay) {
    V.res = row.info.notice;
    V.dlg = {cat:'sys',title:ut('ui.dlg.continue'),options:[]};
    return render();
  }
  if (replay) {
    V.dialogView = replay.view; V.dlg = replay.dialog; V.res = replay.result;
    V.focusAction = replay.result ? null : row.info.resume.action;
    return render();
  }
  pump();
}

const CMD = {
  diplomacy() { const id=document.getElementById('dip-choice')?.value; if (id && executeDiplomacy(S,'player',id,S.t)) {saveAuto(); render();} },
  dipOpen(target) {
    if (V.dlg || V.wait || !S) return;
    V.pop = null;
    V.dip = {
      open: true,
      target: target || V.dip?.target || S.rivals[0]?.id || 'openbi',
      tab: V.dip?.tab || 'pacts',
      term: V.dip?.term || 'compact',
      duration: V.dip?.duration ?? treatyDurations().default,
      blockMethod: V.dip?.blockMethod || 'gpu',
    };
    render();
  },
  dipClose() { if (V.dip) { V.dip.open = false; render(); } },
  dipSelect(id) { if (!V.dip) V.dip = { open: true }; V.dip.target = id; render(); },
  dipTab(tab) { if (!V.dip) V.dip = { open: true }; V.dip.tab = tab; render(); },
  dipBlockMethod(method) { if (!V.dip) V.dip = { open: true }; V.dip.blockMethod = method; render(); },
  dipExec(id) {
    if (!id || !S) return;
    if (executeDiplomacy(S, 'player', id, S.t)) {
      saveAuto();
      actionFeedback({ ok: true, text: describe(S, id) });
      render();
    }
  },
  slots() {
    const current = V.screen === 'title' ? null : S;
    V.slots = slotMenu(ui, current,
      () => ({
        resume: V.dialogView && (V.wait || (V.dlg && !V.dlg.local))
          ? {...V.dialogView.checkpoint(),phase:V.res?'result':'event'} : null,
        notice: !V.dialogView ? V.res : null,
      }),
      resumeSlot,
      () => { V.slots = null; render(); });
  },
  slot(op,id) { return V.slots?.command(op,id); },
  retryEnding: enterEnding,
  finishEnding() { G.finishEnding(S); V.screen = endingPhase(S); render(); },
  lang() { V.actionLine = null; setLang(getLang() === 'zh' ? 'en' : 'zh'); if (V.dlg?.local) { const reopen = V.reopen; V.dlg = null; reopen(); } else render(); },
  new() { V.W = newWizard(); V.screen = 'wizard'; V.dlg = null; render(); },
  continue() { const slot = G.inspectSlot(0); if (slot.state) resumeSlot(slot); else render(); },
  meta() { V.screen = 'meta'; render(); },
  back() { V.screen = 'title'; V.dlg = null; render(); },
  async buy(id) { await withMetaLock(() => G.buyMeta(meta, id)); render(); },
  w(k, a, b) {
    const W = V.W;
    if (k === 'step') W.step = G.clamp(W.step + +a, 0, 4);
    else if (k === 'region') {
      W.region = a; W.logo = LOGOS[a][0].id;
      for (const field of ['name', 'coName']) if (W.autoNames & nameBits[field]) rollName(W, field);
      for (const g of ['seed', 'district']) if (TRAIT[W[g]]?.region && TRAIT[W[g]].region !== a) W[g] = firstOf(g, a);
    }
    else if (k === 'rand') rollName(W, 'name');
    else if (k === 'randco') { rollName(W, 'coName'); rollName(W, 'modelName'); }
    else if (k === 'attr') { const v = W.attrs[a] + +b; if (v >= 5 && v <= 10 && (+b < 0 || ptsLeft(W) > 0)) W.attrs[a] = v; }
    else if (k === 'pick') W[a] = b;
    else if (k === 'brand') W.brand = a;
    else if (k === 'start') {
      for (const field of Object.keys(nameBits)) {
        W[field] = W[field].trim();
        if (!W[field]) { W[field] = defaultName(field); W.autoNames |= nameBits[field]; }
      }
      return startGame({ ...W, traits: wizTraits(W) });
    }
    render();
  },
  // 点员工 / 候选人：在面板旁边冒出气泡，沙盘里对应的小人也会应一声
  who(uid) {
    if (V.dlg || V.wait) return;
    if (V.pop?.uid === uid) { V.pop = null; return render(); }
    const row = lastEl?.closest('.cand'), r = row?.getBoundingClientRect(), z = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--z')) || 1;
    if (!r) return;
    const inLeft = !!row.closest('.left'), panel = row.closest('.left, .right').getBoundingClientRect();
    V.pop = { uid, side: inLeft ? 'left' : 'right', x: Math.round((inLeft ? panel.right + 12 : innerWidth - panel.left + 12) / z), top: Math.round(G.clamp(r.top / z - 30, 92, innerHeight / z - 300)) };
    if (S.staff.some(e => e.uid === uid)) office?.play('say', { who: uid, text: rnd(lines('ui.say.staff')) });
    render();
  },
  card() { if (V.recap) { V.recap = null; pump(); } else { V.impact = null; render(); } },
  tip() {
    const teaching = S.tut?.on;
    dismissTip(S);
    if (teaching && !S.tut.on) {
      let asked = false;
      try { asked = localStorage.getItem('ldt_focusAsked') === '1'; } catch {}
      if (!asked) S.tut.focusPrompt = true;
    }
    saveAuto();
    render();
  },
  // 去做只定位目标，实际执行后再记录完成。
  hint(id) {
    if (V.dlg || V.wait) return;
    const h = V.hints.find(x => x.id === id);
    if (!h) return;
    if (h.go?.ltab) V.ltab = h.go.ltab;
    if (h.go?.rtab) V.rtab = h.go.rtab;
    flash(h.target);
  },
  hintx(id) { finishFocus(S, id); saveAuto(); render(); },
  // 楼层面板：点哪层去哪层
  floor(x) {
    const p = plan();
    if (V.dlg || V.wait || !p) return;
    const n = x === 'all' ? -1 : G.clamp(+x | 0, 0, p.length - 1);
    if (n === V.floor && !office?.lift?.().moving) return;
    goto(n);
  },
  ltab(t) { V.ltab = t; render(); },
  rtab(t) { V.rtab = t; render(); },
  toast() { V.toast = null; ui.querySelector('.toast')?.remove(); },
  menu() {
    V.reopen = CMD.menu;
    localDialog(ut('ui.menu.title'), ut('ui.menu.text'), ut('ui.menu.icon'), [
      { label: ut('ui.menu.resume'), fn() { render(); } },
      { label: ut('ui.menu.settings'), fn() { V.settings = true; render(); } },
      { label: muted ? ut('ui.menu.unmute') : ut('ui.menu.mute'), fn() { setMuted(!muted); render(); } },
      { label: ut('ui.menu.quit'), fn() { saveAuto(); V.screen = 'title'; render(); } },
    ]);
  },
  settings(a) { V.settings = a !== 'close'; render(); },
  gfx(q) { office?.setQuality?.(q, false); render(); },
  fpscap(v) { office?.setFpsCap?.(v === 'auto' ? null : +v); render(); },
  act(id) {
    if (V.dlg || V.wait) return;
    const ap = S.ap, a = look(S), name = () => A.actName(S, A.ACT[id]);
    V.focusAction = V.pending = null;
    let r;
    const view = dialogView(S, state => { const action = A.perform(state, id); if (state === S) r = action; return action?.dialog; }, id);
    if (r?.dialog) { V.dialogView = view; V.focusAction = id; V.pending = { target: 'act:' + id, a, name }; }
    if (S.ap < ap) finishFocus(S, 'act:' + id);
    if (!r) return;
    if (S.over) return pump();
    if (id === 'code') sfx('type');
    playFx();
    if (r.dialog) return openDialog(r.dialog);
    if (r.ok != null) sfx(r.ok ? 'good' : 'bad');
    if (id === 'raise') {
      V.dialogView = null;
      V.dlg = { cat:'sys', title:A.actName(S,A.ACT[id]), icon:A.ACT[id].icon, options:[] };
      V.res = r; render(); return;
    }
    actionFeedback(r, 'act:' + id, a, name); pump();
  },
  push(uid) {
    if (V.dlg || V.wait) return;
    const before = S.ap, a = look(S), project = S.projects.find(p => p.uid === uid), result = G.pushProject(S, uid);
    if (!result) return;
    if (S.ap < before) finishFocus(S, 'push:' + uid);
    saveAuto();
    actionFeedback(result, 'push:' + uid, a, () => tr(project.name), () => result.text);
    render();
  },
  hire(uid) {
    if (V.dlg || V.wait) return;
    const a = look(S), result = A.hire(S, uid);
    if (!result) return;
    if (!result.err) finishFocus(S, 'hire:' + uid);
    saveAuto();
    sfx(result.err ? 'error' : 'hire');
    const who = S.staff.find(e => e.uid === uid);
    actionFeedback(result, 'hire:' + uid, a, () => ut('focus.hire', { 姓名: who.name }), () => G.staffImpact(S, who).lines[0]);
    render();
  },
  fire(uid) {
    if (V.dlg || V.wait) return;
    const e = S.staff.find(x => x.uid === uid);
    V.reopen = () => CMD.fire(uid);
    if (e) localDialog(ut('ui.fire.title', { 名字: e.name }), ut('ui.fire.text', { 月数: P['fire.payMonths'], 金额: G.money(S, P['fire.payMonths'] * e.salary * G.mod(S, 'salaryMult')) }), ut('ui.fire.icon'), [{ label: ut('ui.fire.ok'), fn() { sfx('fire'); const a = look(S); actionFeedback(A.fire(S, uid), 'fire:' + uid, a, () => ut('impact.fire', { 名字: e.name })); render(); } }, { label: ut('ui.fire.no'), fn() { render(); } }]);
  },
  gpu(k) {
    const before = S.gpu, a = look(S);
    A.setGpu(S, gpuTo(k));
    if (S.gpu > before) finishFocus(S, 'gpu:+');
    if (S.gpu !== before) showImpact('gpu:+', a, () => ut('impact.gpu', { 张数: S.gpu }));
    saveAuto();
    render();
  },
  pol(k, v) {
    const a = look(S), same = String(S.policies[k]) === String(v);
    A.setPolicy(S, k, v);
    finishFocus(S, `pol:${k}:${v}`);
    if (!same) showImpact(`pol:${k}`, a, () => POLICIES[k].name + ' · ' + POLICIES[k].opts[v].name);
    saveAuto();
    render();
  },
  next() {
    if (V.dlg || V.wait || S.over) return;
    if (S.ap > 0 && S.t > 1) {                                               // 还有行动点：把参谋建议的事情直接摆成选项
      const sug = hintsNow().filter(h => h.act && !h.later && !A.actionState(S, A.ACT[h.act]).why).slice(0, P['ui.nextSug']);
      V.reopen = CMD.next;
      return localDialog(ut('ui.next.title'), ut('ui.next.text', { 行动点: S.ap }) + (sug.length ? ut('ui.next.sug') : ''), ut('ui.next.icon'), [
        ...sug.map(h => ({ label: ut('ui.next.go', { 行动: A.actName(S, A.ACT[h.act]) }), hint: h.title, fn() { CMD.act(h.act); } })),
        { label: ut('ui.next.ok'), fn: nextMonth }, { label: ut('ui.next.no'), fn() { render(); } },
      ]);
    }
    nextMonth();
  },
  dlg(i) {
    const d = V.dlg;
    if (!d || V.res) return;
    if (i === 'close') { if (d.closable) { V.dlg = null; V.focusAction = V.pending = null; render(); } return; }
    if (d.local) { V.dlg = null; return d.options[+i]?.fn(); }
    const ap = S.ap, a = V.pending && !V.pending.done ? V.pending.a : look(S);
    const r = G.choose(S, d, +i);
    if (V.focusAction && S.ap < ap) finishFocus(S, 'act:' + V.focusAction);
    if (!r?.dialog) V.focusAction = null;
    if (!r) return;
    if (S.over) return pump();
    V.dialogView?.selected(+i, r);
    playFx();
    if (r.dialog) return openDialog(r.dialog);
    if (!r.text && !r.chips.length) return pump();
    if (r.ok != null) { sfx('stamp'); sfx(r.ok ? 'good' : 'bad'); }
    V.res = r; V.resLooks = { a, b: look(S) };
    if (V.pending && !V.pending.done) {                                                         // 弹窗里选定的行动：关掉窗口以后，教学里再出结果卡
      const sprint = S.sprint && V.pending.target === 'act:sprint' && S.sprint.id;
      Object.assign(V.pending, { done: true, b: V.resLooks.b, result: { ok: r.ok }, note: sprint ? () => ut('impact.sprint', { 功能: FEAT[sprint].name, 说明: FEAT[sprint].desc, 月: Math.max(1, Math.ceil((S.sprint.need - S.sprint.done) / Math.max(0.1, G.power(S, 'eng') * G.mod(S, 'devMult')))) }) : null });
    }
    render();
  },
  res() { if (V.res) pump(); },
};

const EVENTS_FIRST = new Set(['act', 'hire', 'fire', 'push', 'gpu', 'pol', 'next', 'dipOpen', 'diplomacy']);
export function boot(root, scene) {
  ui = root; office = scene;
  // 手机竖屏放不下这套界面：盖一层「请横过来」（只在竖屏窄屏时由 CSS 显示）
  crisisEl = document.querySelector('.crisis-edge') || document.body.appendChild(Object.assign(document.createElement('div'), { className: 'crisis-edge' }));
  onLanguage(() => {
    document.documentElement.lang = getLang() === 'en' ? 'en' : 'zh-CN';
    document.body.classList.toggle('lang-en', getLang() === 'en');
    document.title = text('ui.title.sub') || text('ui.title.name');
    document.querySelector('.rotate-hint')?.remove();
    document.body.insertAdjacentHTML('beforeend', `<div class="rotate-hint"><b>↻</b><span>${uh('ui.rotate.h')}</span><small>${uh('ui.rotate.tip')}</small></div>`);
  });
  const fit = () => { document.documentElement.style.setProperty('--z', G.clamp(Math.min(innerWidth / 1280, innerHeight / 720), 0.5, 1.3).toFixed(3)); syncScene(); };
  addEventListener('resize', fit);
  document.addEventListener('change',e=>{
    if(e.target.id==='dip-duration'){if(V.dip)V.dip.duration=Number(e.target.value);else V.pactDuration=Number(e.target.value);render();}
    else if(e.target.id==='dip-term'){if(V.dip)V.dip.term=e.target.value;render();}
  });
  reducedMotion?.addEventListener('change', syncScene);
  if (import.meta.env.DEV && office?.debug?.room && new URLSearchParams(location.search).get('truck') === '1') {
    const room = office.debug.room, delay = 6000;
    let nextRackAt = performance.now() + delay;
    setInterval(() => {
      const now = performance.now();
      if (V.screen !== 'play' || !S || document.hidden) { nextRackAt = now + delay; return; }
      if (room.deliveryIdleSince === null || now < Math.max(nextRackAt, room.deliveryIdleSince + delay)) return;
      const capacity = room.L.rackRow * 3;
      const current = previewRacks ?? (S.ownModel ? Math.min(capacity, Math.ceil(Math.log2(S.gpu / 8 + 1))) : 0);
      nextRackAt = now + delay;
      previewRacks = current >= capacity ? 0 : current + 1; syncScene();
    }, 250);
  }
  ui.addEventListener('click', e => {
    const el = e.target.closest('[data-a]');
    if (!el || el.disabled) return;
    const [cmd, ...args] = el.dataset.a.split(':');
    if (V.pop && cmd !== 'who') V.pop = null;
    if (V.recap && S?.q.length && EVENTS_FIRST.has(cmd)) return CMD.card();      // 回顾还开着、这个月的事件还没放：先放事件，再让玩家动手
    lastEl = el; const snd = CLICK_SND[cmd]; if (snd !== null) sfx(snd || 'click'); CMD[cmd]?.(...args);
  });
  // 点别处时收起员工气泡（只摘掉元素，不重绘，免得吃掉这次点击）
  document.addEventListener('pointerdown', e => { if (V.pop && !e.target.closest?.('.pop, .cand')) { V.pop = null; ui.querySelector('.pop')?.remove(); } });
  ui.addEventListener('input', e => {
    if (e.target.dataset?.s) return setting(e.target.dataset.s, e.target);
    const f = e.target.dataset?.f;
    if (!f || !V.W) return;
    V.W[f] = e.target.type === 'checkbox' ? e.target.checked : e.target.value;
    if (f in nameBits) V.W.autoNames &= ~nameBits[f];
    if (f === 'coName') { const live = ui.querySelector('[data-live="co"]'); if (live) live.textContent = e.target.value; syncScene(); }
  });
  addEventListener('keydown', e => {
    if (V.slots) { if (e.key === 'Escape') V.slots.escape(); return; }
    if (V.settings) { if (e.key === 'Escape') CMD.settings('close'); return; }
    if (V.dip?.open) { if (e.key === 'Escape') CMD.dipClose(); return; }
    if (e.target.tagName === 'INPUT' || e.target.tagName === 'SELECT' || V.screen !== 'play') return;
    if (!V.dlg && (V.recap || V.impact) && cardNow() && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); return CMD.card(); }
    if (V.dlg) { if (V.res && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); CMD.res(); } else if (!V.res && /^[1-4]$/.test(e.key)) CMD.dlg(String(+e.key - 1)); else if (e.key === 'Escape') CMD.dlg('close'); }
    else if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); CMD.next(); }
    else if (plan() && ['ArrowUp', 'ArrowDown', 'PageUp', 'PageDown', 'Home'].includes(e.key)) {     // ↑↓ 换楼层，Home 看全楼
      e.preventDefault();
      const p = plan(), cur = floorNow() < 0 ? p.length : V.floor, n = e.key === 'Home' ? p.length : G.clamp(cur + (e.key === 'ArrowUp' || e.key === 'PageUp' ? 1 : -1), 0, p.length);
      if (n !== cur) goto(n >= p.length ? -1 : n);
    }
  });
  // 声音要等玩家第一次点击或按键才能开（浏览器的规定）
  const unlock = () => audio.unlock();
  addEventListener('pointerdown', unlock, true); addEventListener('keydown', unlock, true);
  let hoverEl = null, foreseeEl = null;
  ui.addEventListener('pointerover', e => {
    const el = e.target.closest?.('.opt, .act, .tab, .pcard, .dip-node, .dip-act-card .btn');
    if (el !== hoverEl) { hoverEl = el; if (el && !el.disabled) sfx('hover'); }
    const can = e.target.closest?.('.act, [data-a^="hire:"], [data-a^="gpu:"], [data-a^="pol:"]');
    if (can !== foreseeEl) { foreseeEl = can; showForesee(e.pointerType === 'touch' || can?.disabled ? null : can); }
    const node = e.target.closest?.('.dip-node');
    if (node) {
      const wrap = node.closest('.dip-graph-wrap'), id = node.dataset.node;
      if (wrap && id) {
        wrap.classList.add('hovering');
        for (const p of wrap.querySelectorAll('.dip-edge')) p.classList.toggle('hi', p.dataset.ea === id || p.dataset.eb === id);
      }
    }
  });
  ui.addEventListener('pointerout', e => {
    const node = e.target.closest?.('.dip-node');
    if (node && !node.contains(e.relatedTarget)) {
      const wrap = node.closest('.dip-graph-wrap');
      if (wrap) {
        wrap.classList.remove('hovering');
        for (const p of wrap.querySelectorAll('.dip-edge')) p.classList.remove('hi');
      }
    }
  });
  try { V.fps = localStorage.getItem('ldt_fps') === '1'; V.hintsOff = localStorage.getItem('ldt_monthlyFocus') === '0'; V.themeFxOff = localStorage.getItem('ldt_themefx') === '0'; } catch { /* 读不到就用默认 */ }
  setInterval(() => {
    audio.setScene(sceneAudio());
    const f = ui.querySelector('.fps'); if (f) f.textContent = fpsText();
    const p = ui.querySelector('[data-live="perf"]'); if (p) p.textContent = perfText();
  }, 500);
  if (import.meta.env?.DEV) window.__game = { get S() { return S; }, G, A, pump, render, office, audio };   // 仅开发模式：调试用
  if (visualAudit) {
    const mergePatch = (dst, src) => {
      for (const [k, v] of Object.entries(src)) {
        if (v && typeof v === 'object' && !Array.isArray(v) && dst[k] && typeof dst[k] === 'object' && !Array.isArray(dst[k])) {
          mergePatch(dst[k], v);
        } else {
          dst[k] = structuredClone(v);
        }
      }
    };
    window.loadVisualScene = (snapshot, scene, language) => {
      setLang(language);
      clearTimeout(toastTimer);
      V.slots = null; V.settings = false; V.wait = false;
      resetView();
      if (scene.screen === 'title' || scene.screen === 'meta') {
        if (snapshot) G.saveGame(unmark(snapshot));
        S = null;
        V.screen = scene.screen;
        V.dlg = V.res = V.dialogView = null;
        office.debug.stage.st.capture = scene.camera;
        office.debug.stage.st.lapse = 0;
        render();
        office.debug.stage.setTime(scene.screen === 'meta' ? 10.2 : 16.4, 0, false);
        office.debug.stage.setWeather('clear');
        office.debug.stage.refreshSky();
        return 0;
      }
      if (scene.screen === 'wizard') {
        S = null;
        V.W = newWizard();
        V.W.step = G.clamp((scene.step ?? 1) - 1, 0, 4);
        V.W.tutorial = true;
        V.W.autoNames = 7;
        for (const field of Object.keys(nameBits)) V.W[field] = namePool(field, V.W.region)[0];
        V.screen = 'wizard';
        V.dlg = V.res = V.dialogView = null;
        office.debug.stage.st.capture = scene.camera;
        office.debug.stage.st.lapse = 0;
        render();
        office.debug.stage.setTime(10.2, 0, false);
        office.debug.stage.setWeather('clear');
        office.debug.stage.refreshSky();
        return 0;
      }
      S = unmark(snapshot);
      if (scene.patch) mergePatch(S, scene.patch);
      V.screen = 'play';
      V.ltab = scene.ltab || 'rd';
      V.rtab = scene.rtab || 'board';
      V.dlg = V.res = V.dialogView = null;
      office.debug.stage.st.capture = scene.camera;
      office.debug.stage.st.lapse = 0;
      if (scene.screen === 'prelude' || scene.screen === 'end') {
        V.summary = G.finalize(S, meta);
        V.screen = scene.screen;
        V.toast = null;
        render();
        return S.rs;
      }
      if (scene.event) S.q.push({ type: 'event', id: scene.event, ctx: {} });
      if (scene.draft) S.q.push({ type: 'draft' });
      pump();
      if (scene.action) CMD.act(scene.action);
      if (scene.choose != null && V.dlg && !V.res) CMD.dlg(String(scene.choose));
      if (scene.who) document.querySelector(`[data-a="who:${scene.who}"]`)?.click();
      if (scene.hook === 'toast-change') {
        CMD.act('code');
        clearTimeout(toastTimer);
      } else if (scene.hook === 'toast-month') {
        toast({ text: ut('ui.month.toast', { 日期: G.dateStr(S.t - 1), 收入: G.money(S, S.last.rev), 支出: G.money(S, S.last.cost), 净: G.money(S, S.last.net, true) }) });
        clearTimeout(toastTimer);
        render();
      } else if (scene.hook === 'menu') {
        CMD.menu();
      } else if (scene.hook?.startsWith('fire:')) {
        CMD.fire(scene.hook.slice(5));
      } else if (scene.hook === 'focus-prompt') {
        reminderPrompt();
      } else if (scene.hook === 'next') {
        CMD.next();
      } else if (scene.hook === 'slots') {
        CMD.slots();
      } else if (scene.hook === 'settings') {
        CMD.settings('open');
      } else if (scene.hook === 'diplomacy') {
        CMD.dipOpen(scene.target);
      }
      if (S.t !== scene.month || (scene.action && !V.dlg)) throw Error('Unexpected capture state');
      return S.rs;
    };
  }
  fit(); render();
}
