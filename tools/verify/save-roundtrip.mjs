import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, mkdirSync, readFileSync, writeFileSync, existsSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { perform } from '../../src/game/actions.js';
import * as game from '../../src/game/engine.js';
import { diplomaticMenu, diplomacyLines, executeDiplomacy } from '../../src/game/diplomacy.js';
import { dialogView, restoreDialog } from '../../src/ui/dialog-view.js';
import { deleteSlot, slotKey } from '../../src/game/save-slots.js';
import { mkSetup, drain, playMonth } from '../bot.mjs';
import { seeded } from '../parity/operations.mjs';
import { advanceTutorial, dismissTip, currentTip } from '../../src/ui/tutorial.js';

const dir = mkdtempSync(join(tmpdir(), 'liandan-store-')), input = join(dir,'js'), output = join(dir,'cs');
mkdirSync(input); mkdirSync(output);
let active = input;
const file = key => join(active,key+'.json');
globalThis.localStorage = {
  getItem: key => existsSync(file(key)) ? readFileSync(file(key),'utf8') : null,
  setItem: (key,value) => writeFileSync(file(key),value), removeItem: key => rmSync(file(key),{force:true}),
};
function diskState(dir) {
  const state = JSON.parse(readFileSync(join(dir,'ldt_save_v1.json'),'utf8'));
  delete state._slot;
  return state;
}
function run(...operation) {
  const proc = spawnSync('dotnet',['unity/.build/KernelCli/bin/Release/net8.0/KernelCli.dll','save-roundtrip',input,output,...operation],{stdio:'inherit'});
  if(proc.error) throw proc.error; assert.equal(proc.status,0);
}
try {
  Math.random = seeded(2026);
  const meta = {...game.loadMeta(), points: 12, runs: 2, best: 50, own: {m_cash:1}, ach:{demo:1}, ends:{small:1}, extra:{keep:true}};
  game.saveMeta(meta);
  const state = game.newGame({...mkSetup({region:'bay',route:'model',track:'chat'},'clean'),name:'叉AI',coName:'第一性原理',modelName:'太上',autoNames:6},meta); state.runId='roundtrip'; drain(state); game.saveGame(state);
  const fixtures = [
    {key:'bay/model/chat/clean#0',slot:1,month:2,steps:6},
    {key:'bay/model/chat/clean#1',slot:2,month:35,steps:8},
    {key:'sz/app/code/shady#2',slot:3,month:5,steps:5},
  ];
  const expectedSlots = [];
  for (const f of fixtures) {
    const [region,route,track,style] = f.key.split(/[/#]/);
    let seed = 2166136261;
    for (const c of f.key) seed = Math.imul(seed^c.charCodeAt(0),16777619);
    const months = [];
    for (const reload of [false,true]) {
      Math.random = seeded(seed);
      let s = game.newGame(mkSetup({region,route,track},style),{});
      drain(s,null,style==='shady');
      for (let m=1; m<=f.month+f.steps; m++) {
        if (!reload) months.push(structuredClone(s));
        else {
          if (m === f.month) game.saveSlot(f.slot,s,null,null,'trial');
          if (m >= f.month) {
            game.saveSlot(0,s,game.inspectSlot(0).raw,null,'trial');
            s = game.loadGame();
          }
          assert.deepEqual(s,months[m-1],f.key+' month '+m);
        }
        if (m < f.month+f.steps) playMonth(s,style);
      }
    }
    expectedSlots[f.slot] = months.at(-1);
  }
  writeFileSync(join(input,'slots.json'),JSON.stringify(fixtures));
  const eventState = game.newGame(mkSetup({region:'bay',route:'model',track:'chat'},'clean'),{});
  const event = dialogView(eventState,game.nextDialog);
  game.saveSlot(4,eventState,null,event.checkpoint());
  const damaged = JSON.parse(game.inspectSlot(4).raw);
  damaged.cash++;
  const broken = [JSON.stringify(damaged),'{"v":0}','{"v":2}'];
  for (const [n,status] of ['corrupt','old','future'].entries()) {
    const key = slotKey(n+6); localStorage.setItem(key,broken[n]);
    assert.equal(game.inspectSlot(n+6).status,status);
    assert.throws(()=>game.saveSlot(n+6,eventState,broken[n]));
    assert.equal(localStorage.getItem(key),broken[n]);
  }
  assert.equal(game.inspectFile('{"v":1,"co":{}}').status,'corrupt');
  run('slots'); active=output;
  for (const f of fixtures) {
    const slot = game.inspectSlot(f.slot);
    assert.equal(slot.info.source,'trial'); assert.ok(Number.isFinite(Date.parse(slot.info.savedAt)));
    assert.deepEqual(slot.state,expectedSlots[f.slot],f.key+' C# → JS');
  }
  const exchanged = game.inspectSlot(4);
  const replay = restoreDialog(exchanged.state,exchanged.info.resume);
  assert.deepEqual(replay.state,eventState);
  game.choose(replay.state,replay.dialog,0); game.choose(eventState,event.original,0);
  assert.deepEqual(replay.state,eventState); assert.deepEqual(game.inspectSlot(5).state,eventState);
  active=input;
  game.importSlot(5,exchanged.raw,null);
  assert.equal(game.inspectSlot(5).raw,exchanged.raw,'import preserves the exported file');
  assert.throws(()=>game.importSlot(5,broken[2],exchanged.raw));
  assert.equal(game.inspectSlot(5).raw,exchanged.raw);
  for (let id=6;id<=8;id++) {
    assert.equal(game.inspectSlot(id).status,'empty');
    localStorage.setItem(slotKey(id),broken[id-6]); deleteSlot(id,broken[id-6]);
    assert.equal(game.inspectSlot(id).status,'empty');
  }
  localStorage.setItem(slotKey(0),broken[2]);
  assert.equal(game.saveGame(state),false);
  assert.equal(localStorage.getItem(slotKey(0)),broken[2]);
  deleteSlot(0,broken[2]);
  game.saveGame(state);
  console.log('JS / C# 多槽往返、三个对拍种子的逐月完整状态和随机数、事件选项恢复通过。');
  const users=[0,0.29999999999999999,19.610832183283492,1.25,99.99,100,100.5,9999.9,10000,12034.56];
  const people=['res','eng','ops','biz','legal'].map(role=>({...state.cands[0],role})).concat(state.staff);
  writeFileSync(join(input,'sample.json'),JSON.stringify({users,people})); run('dashboard');
  const board=game.board(state).map(({id,...row})=>row), impacts=people.map(person=>game.staffImpact(state,person));
  assert.deepEqual(JSON.parse(readFileSync(join(output,'dashboard.json'),'utf8')),{
    users:users.map(game.fmtUsers),board,impact:impacts.map(i=>[...i.lines,i.quirk].filter(Boolean).join('\n')),salaries:impacts.map(i=>game.money(state,i.salary))});
  assert.deepEqual(diskState(output),JSON.parse(JSON.stringify(state)),'展示不能改档');
  console.log('展示比对通过：用户数边界、榜单、五个岗位的贡献说明和工资。');
  const ceoDir=join(dir,'ceo');
  const check=spawnSync('dotnet',['unity/.build/KernelCli/bin/Release/net8.0/KernelCli.dll','ceo-check',ceoDir],{stdio:'inherit'});
  if(check.error) throw check.error;
  assert.equal(check.status,0);
  active=ceoDir;
  const withCeos=game.loadGame();
  const extensions=Object.fromEntries(Object.entries(withCeos).filter(([key])=>key.startsWith('ceo')).map(([key,value])=>[key,structuredClone(value)]));
  assert.ok(extensions.ceoMonths['1'].receipt && extensions.ceoMemory.openbi && extensions.ceoSettled);
  drain(withCeos);
  const webMonth=withCeos.t;
  game.endMonth(withCeos); game.saveGame(withCeos);
  const continued=game.loadGame();
  assert.equal(continued.t,webMonth+1);
  assert.ok(continued.rivals.every(r=>r.moves[webMonth]));
  for(const [key,original] of Object.entries(extensions)) assert.deepEqual(continued[key],original,key);
  active=join(ceoDir,'breach');
  const breached=game.loadGame();
  const journal=structuredClone(breached.ceoMonths['1']);
  const decision=journal.report.find(row=>row.status==='breach');
  assert.ok(decision);
  assert.equal(journal.evidence[decision.evidence].agreement,decision.ref);
  game.saveGame(breached);
  assert.deepEqual(game.loadGame().ceoMonths['1'],journal);
  active=input;
  console.log('Unity 假模型存档在网页读入、决策树推进和再次保存后，CEO 扩展字段逐项一致。');
  // Simulate an old save and proposals from a decision provider outside the tree.
  const legacy = structuredClone(state), [rival] = legacy.rivals;
  for (const r of legacy.rivals) { delete r.budget; delete r.trust; delete r.moves; }
  game.saveGame(legacy);
  const proposals = [
    ['unknown', 'compute', legacy.t], [rival.id, 'compute', legacy.t - 1],
    [rival.id, 'invented', legacy.t], [rival.id, 'poach', legacy.t],
    [rival.id, 'compute', legacy.t], [rival.id, 'compute', legacy.t],
  ].map(([rival, action, month]) => ({rival, action, month}));
  writeFileSync(join(input,'proposals.json'),JSON.stringify(proposals));
  const sampleMenu = game.rivalActionMenu(legacy, rival.id);
  sampleMenu.find(m => m.id === 'compute').fx.rival.cap = 999;
  const outcomes = proposals.map(({rival, action, month}) => {
    const before = JSON.stringify(legacy), menu = game.rivalActionMenu(legacy,rival);
    const ok = game.executeRivalAction(legacy, rival, action, month);
    if (!ok) assert.equal(JSON.stringify(legacy), before);
    return {menu, ok};
  });
  assert.deepEqual(outcomes.map(r => r.ok), [false,false,false,false,true,false]);
  run('rival-actions');
  assert.deepEqual(JSON.parse(readFileSync(join(output,'proposals.json'))), outcomes);
  game.endMonth(legacy);
  assert.deepEqual(diskState(output),JSON.parse(JSON.stringify(legacy)));
  assert.ok(legacy.rivals.every(r => Object.keys(r.moves).length === 1));
  assert.ok(!game.rivalActionMenu(legacy,rival.id).some(m => m.id === 'compute'));
  console.log('对手提案比对通过：旧档、可选菜单、跨月和重复提案、条件校验、冷却、混合决策月结。');
  for(const [month,extra] of [...Array.from({length:11},(_,index)=>[index+1,{}]),[1,{cash:0}],[1,{exposed:1}],[1,{dirt:[{sev:1}]}],[1,{chains:{demo:{}}}],[1,{projects:[{}]}],[1,{perks:['demo']}],[99,{perks:['demo'],projects:[{}]}]]){
    const sample={...structuredClone(state),t:month,...extra,tut:{on:true,open:{},queue:[],dirt0:0}};
    game.saveGame(sample);run('tutorial');advanceTutorial(sample);const expected=[structuredClone(sample.tut)];
    while(currentTip(sample)){dismissTip(sample);expected.push(structuredClone(sample.tut));}assert.deepEqual(JSON.parse(readFileSync(join(output,'tutorial.json'))),expected,'教学步骤 '+month);
  }
  console.log('教学比对通过：开放顺序、提早触发、队列消费和结束状态。');
  for (const mode of ['current','month','legacy','settle','ended','version','broken']) {
    active=input; localStorage.removeItem('ldt_save_v1'); game.saveMeta(meta); game.saveGame(state);
    if(mode==='legacy') { const old=JSON.parse(localStorage.getItem('ldt_save_v1')); for(const key of ['projects','chains','quotaAdd','ideoAt','quotaEarn','diplomacy'])delete old[key]; delete old.flags.autoNames; delete old._slot; old.stage=2; old.co.office=0; localStorage.setItem(slotKey(0),JSON.stringify(old)); assert.ok(game.inspectSlot(0).legacy); }
    if(mode==='ended')game.saveGame({...state,over:{id:'ipo'}});
    if(mode==='version')localStorage.setItem('ldt_save_v1', JSON.stringify({...state,v:2}));
    if(mode==='broken')localStorage.setItem('ldt_save_v1','{');
    const expected=game.loadGame(); let summary=null;
    if(mode==='month')game.endMonth(expected);
    if(mode==='settle') {const over={id:'acquired',val:1234,pay:567}; writeFileSync(join(input,'ending.json'),JSON.stringify(over)); expected.over=over; summary=game.finalize(expected,game.loadMeta()); game.saveGame(state);}
    const expectedMeta=game.loadMeta(); if(mode==='settle')game.saveMeta(meta);
    run(...(['month','settle'].includes(mode)?[mode]:[])); active=output;
    assert.deepEqual(game.loadGame(),expected,mode);
    if(expected && mode!=='settle')assert.deepEqual(diskState(active),JSON.parse(JSON.stringify(expected)),mode+'：原始字段');
    assert.deepEqual(game.loadMeta(),expectedMeta,mode+'：局外进度');
    if(summary)assert.deepEqual(JSON.parse(readFileSync(join(output,'result.json'),'utf8')),summary);
  }
  active=input;
  localStorage.removeItem(slotKey(0)); // The preceding case intentionally left a damaged autosave.
  const dip=structuredClone(state);
  dip.t=4; dip.cash=1000;
  // Force only the non-participating CEOs to stand down, keeping the normal auction calendar.
  for (const r of dip.rivals) {r.moves={};r.budget=10; r.rel=10;r.trust=10;}
  dip.rivals.find(r=>r.id==='xai').bench=100;
  dip.staff.push({...dip.cands[0],role:'res',skill:10,uid:'chief',name:'顾明'});
  const startingDiplomacy=structuredClone(dip);
  function exchange(steps) {
    assert.ok(game.saveGame(dip));
    writeFileSync(join(input,'diplomacy.json'),JSON.stringify(steps));
    const replies=[];
    for(const [actor,id,month] of steps) {
      if (actor==='month') {
        for(const r of dip.rivals) if (!r.moves?.[dip.t]) game.executeRivalAction(dip,r.id,'contract',dip.t);
        game.endMonth(dip); continue;
      }
      if (actor==='headhunt') {
        const offer=diplomaticMenu(dip,'player').find(m=>m.id===id);
        const dialog=perform(dip,'headhunt').dialog;
        const index=dialog.options.findIndex(o=>o.label===offer.name);
        assert.ok(index>0);
        replies.push(JSON.parse(JSON.stringify(game.choose(dip,dialog,index))));
        continue;
      }
      const before=JSON.stringify(dip);
      const menu=actor==='player'?diplomaticMenu(dip,actor):game.rivalActionMenu(dip,actor);
      const ok=actor==='player'?executeDiplomacy(dip,actor,id,month):game.executeRivalAction(dip,actor,id,month);
      if(!ok)assert.equal(JSON.stringify(dip),before);
      replies.push({listed:menu.some(m=>m.id===id),ok});
    }
    run('diplomacy');
    assert.deepEqual(JSON.parse(readFileSync(join(output,'diplomacy.json'))),{replies,lines:diplomacyLines(dip)});
    assert.deepEqual(diskState(output),JSON.parse(JSON.stringify(dip)));
    return replies.map(r=>r.ok);
  }
  assert.deepEqual(exchange([['player','dip/ally/openbi/notAllowed/8',4],['player','dip/ally/openbi/bloc/13',4],
    ['player','dip/ally/openbi/bloc/8',3],['player','dip/ally/openbi/bloc/8',4],['player','dip/leave/player',4],
    ['misan','dip/join/player',4],['month']]),[false,false,false,true,false,false]);
  assert.deepEqual(exchange([['player','dip/approve/misan',5],['misan','dip/join/player',5],
    ['openbi','dip/block/xai/gpu',5],['month']]),[true,true,true]);
  assert.ok(dip.diplomacy.markets.xai.gpu>0 && dip.rivals.find(r=>r.id==='misan').reg>0);
  const edgeTrust=dip.rivals.map(r=>r.trust);
  assert.deepEqual(exchange([['player','dip/poach/openbi/openbi.res',6]]),[true]);
  assert.deepEqual(dip.rivals.map(r=>r.trust),edgeTrust.map(v=>v-10));
  assert.deepEqual(exchange([['openbi','dip/counter/openbi.res/2',6],['month'],['openbi','dip/counter/openbi.res/2',7],['month'],
    ['player','dip/raise/openbi.res/3',8],['month']]),[false,true,true]);
  assert.equal(dip.diplomacy.people['openbi.res'],'player');
  assert.deepEqual(exchange([['xai','dip/poach/player/player.res',9],['month'],['player','dip/equity/player.res',10],['month']]),[true,true]);
  assert.ok(dip.staff.some(e=>e.uid==='chief') && dip.diplomacy.guards['player.res']>dip.t);
  Object.assign(dip,structuredClone(startingDiplomacy));
  dip.model.bench=110;
  assert.deepEqual(exchange([['openbi','dip/ally/misan/bloc/8',4],['goggle','dip/join/openbi',4],['month']]),[true,true]);
  const coalition=structuredClone(dip);
  for (const [method,response] of [['gpu','negotiate/openbi'],['eco','report/openbi'],['press','bribe/misan']]) {
    Object.assign(dip,structuredClone(coalition));
    const rent=game.gpuPrice(dip), revenue=game.revenue(dip);
    assert.deepEqual(exchange([['openbi','dip/block/player/'+method,5]]),[true]);
    if (method==='gpu') assert.ok(game.gpuPrice(dip)>rent);
    if (method==='eco') {const reduced=game.revenue(dip);assert.ok(reduced.api<revenue.api && reduced.b2b<revenue.b2b);}
    assert.deepEqual(exchange([['player','dip/'+response,5]]),[true]);
    const pact=dip.diplomacy.pacts[0];
    if(method==='press') assert.ok(!pact.members.includes('misan') && dip.diplomacy.counts.breach);
    else assert.equal(pact.target,undefined);
  }
  Object.assign(dip,structuredClone(startingDiplomacy));
  assert.deepEqual(exchange([['xai','dip/poach/player/player.res',4],['month'],['month']]),[true]);
  assert.equal(dip.diplomacy.personnel['player.res'].uid,'chief');
  assert.ok(!dip.staff.some(e=>e.uid==='chief'));
  assert.deepEqual(exchange([['player','dip/poach/xai/player.res',6],['month'],['month']]),[true]);
  assert.equal(dip.staff.filter(e=>e.uid==='chief').length,1);
  Object.assign(dip,structuredClone(startingDiplomacy));
  exchange([['headhunt','dip/poach/openbi/openbi.res',4]]);
  assert.equal(dip.diplomacy.bids[0].person,'openbi.res');
  assert.equal(dip.ap,startingDiplomacy.ap-1);
  console.log('外交互读通过：名单与期限、多人同意、封锁投票与监管、全网扣信、三轮报价、关键员工股权留任。');
  console.log('存档互读通过：当前档、跨端推进一月、旧档迁移、结算、已结束、版本错误、损坏 JSON。');
} finally {rmSync(dir,{recursive:true,force:true});}
