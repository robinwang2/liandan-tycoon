// Real endings from the unchanged parity baseline. --kernel additionally replays
// each seed in C# and exchanges the interrupted saves between both implementations.
import assert from 'node:assert/strict';
import { mkdtempSync, mkdirSync, readFileSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { execFileSync } from 'node:child_process';
import * as G from '../../src/game/engine.js';
import { beginEndingJournal, endingCard, endingPhase } from '../../src/game/ending-show.js';
import { ENDINGS } from '../../src/data/defs.js';
import { setLang } from '../../src/i18n/index.js';
import { setups, mkSetup, drain, playMonth } from '../bot.mjs';
import { seeded } from '../parity/operations.mjs';

function play(key, journal) {
  const [region,route,track,style,seed]=key.split(/[/#]/);
  const setup={region,route,track,style,seed:Number(seed)};
  let hash=2166136261;
  for(const c of key)hash=Math.imul(hash^c.charCodeAt(0),16777619);
  Math.random=seeded(hash);setLang('zh');
  const state=G.newGame(mkSetup({region,route,track},style),{});
  if(journal)beginEndingJournal(state);
  drain(state,null,style==='shady');
  for(let month=0;!state.over && month<80;month++)playMonth(state,style);
  assert.ok(state.over,key);
  return {state,setup};
}

if(process.argv.includes('--frequency')) {
  const counts=Object.fromEntries(Object.keys(ENDINGS).map(id=>[id,0]));
  for(const style of ['clean','shady','advice'])for(const {region,route,track} of setups)for(let seed=0;seed<16;seed++) {
    const {state}=play([region,route,track,style].join('/')+'#'+seed,false);
    counts[state.over.id]++;
  }
  const total=Object.values(counts).reduce((a,b)=>a+b,0);
  assert.equal(total,768);
  for(const [id,n] of Object.entries(counts))console.log(id,ENDINGS[id].name,n,(n/total*100).toFixed(2)+'%');
  process.exit(0);
}
const dir=mkdtempSync(join(tmpdir(),'liandan-endings-'));
const baseline=JSON.parse(readFileSync(new URL('../parity/baseline.json',import.meta.url)));
const ids=['bankrupt','ipo','ousted','jail','giant'];
try {
  for(const id of ids) {
    const {key}=baseline.games.find(g=>g.end===id);
    const {state,setup}=play(key,true);
    assert.equal(state.over.id,id);
    assert.equal(endingPhase(state),'prelude');
    const zh=endingCard(state);
    assert.ok(zh.history.length>=1 && zh.history.length<=3);
    if(['jail','bankrupt','ousted'].includes(id))assert.ok(zh.choice);
    setLang('en');const en=endingCard(state);setLang('zh');
    assert.doesNotMatch(JSON.stringify(en),/\p{Script=Han}/u);
    assert.ok(en.history.every(line=>!line.includes('{')));
    assert.ok(ENDINGS[id].seconds>=5 && ENDINGS[id].seconds<=12);

    const disk=new Map(); let failKey='ldt_save_v1';
    globalThis.localStorage={
      getItem:k=>disk.get(k)??null,
      setItem(k,v){if(k===failKey)throw Error('simulated disk interruption');disk.set(k,v);},
    };
    assert.throws(()=>G.finalize(state,G.loadMeta()),/interruption/);
    assert.equal(G.loadMeta().points,0);assert.equal(state.settled,undefined);
    failKey='ldt_meta_v1';
    assert.throws(()=>G.finalize(state,G.loadMeta()),/interruption/);
    assert.equal(G.loadMeta().runs,0);assert.ok(G.loadGame().settled);
    const fixture=join(dir,id);mkdirSync(fixture);
    writeFileSync(join(fixture,'ldt_save_v1.json'),disk.get('ldt_save_v1'));
    failKey=null;
    const summary=G.finalize(G.loadGame(),G.loadMeta()),meta=G.loadMeta();
    assert.equal(meta.runs,1);assert.equal(meta.points,summary.points);assert.equal(meta.ends[id],1);
    writeFileSync(join(fixture,'expected.json'),JSON.stringify({setup,zh,en,meta,summary}));
    for(const path of ['exit during card','exit during animation','skip','finish','reopen summary']) {
      const restored=G.loadGame();
      assert.deepEqual(G.finalize(restored,G.loadMeta()),summary);
      if(path==='skip' || path==='finish')G.finishEnding(restored);
      assert.equal(endingPhase(G.loadGame()),path.startsWith('exit')?'prelude':'end');
      assert.deepEqual(G.loadMeta(),meta);
    }
    // An old completed save must not restore points already spent. Another run
    // reaching the same ending still earns its own reward.
    G.saveMeta({ ...meta, points: 0 });
    G.finalize(G.loadGame(),G.loadMeta());
    assert.equal(G.loadMeta().points,0);
    const another=structuredClone(state);
    delete another.settled; delete another.runId;
    beginEndingJournal(another);
    const second=G.finalize(another,G.loadMeta());
    assert.equal(second.newEnd,false);assert.equal(G.loadMeta().ends[id],2);
    assert.equal(G.loadMeta().points,second.points);
    console.log(id,key,zh.history.length+' history entries, one credit per run');
  }
  if(process.argv.includes('--kernel')){
    const pack=join(dir,'en.json');
    execFileSync(process.execPath,['tools/unity/export-i18n.mjs',dir],{stdio:'inherit'});
    execFileSync('dotnet',['unity/.build/KernelCli/bin/Release/net8.0/KernelCli.dll','ending-check',dir,pack],{stdio:'inherit'});
  }
} finally {rmSync(dir,{recursive:true,force:true});}
