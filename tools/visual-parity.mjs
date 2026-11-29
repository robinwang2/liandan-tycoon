import fs from 'node:fs/promises';
import { existsSync } from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';
import { spawnSync } from 'node:child_process';
import { createServer } from 'vite';
import sharp from 'sharp';
import { fixtureId } from './visual/fixture.mjs';

const root = path.resolve(import.meta.dirname,'..');
const fixtures = path.join(root,'tools/visual');
const json = async file => JSON.parse(await fs.readFile(file,'utf8'));
const manifest = await json(path.join(fixtures,'scenes.json'));
const limits = await json(path.join(fixtures,'thresholds.json'));
const args = process.argv.slice(2);
const outputIndex = args.indexOf('--out');
if (outputIndex !== -1 && !args[outputIndex+1]) throw Error('Missing --out directory');
const output = path.resolve(outputIndex === -1 ? path.join(root,'unity/.build','visual-'+Date.now()) : args[outputIndex+1]);
const comparing = args.includes('--compare'), webOnly = args.includes('--web');
if (comparing && (webOnly || outputIndex===-1)) throw Error('--compare requires --out and existing web/ and unity/ captures');
const write = (file,value) => fs.writeFile(file,JSON.stringify(value,null,2)+'\n');
const html = text => String(text).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
const fingerprint = fixtureId();
// Names match Autoplay.Visual.cs. Conditional elements must agree on both sides.
const parts = {top:'.top',left:'.left',right:'.right',focus:'.focus-card',furnace:'.widgets .furnace',
  product:'.widgets .furnace + .w',ticker:'.bottom .ticker',save:'.slot-entry',modal:'.veil .pdx'};
const bodyText = {action:'.act .bd small',rank:'.lb .nm small',focus:'.focus-card p',ticker:'.ticker span',dialog:'.pdx-text',choice:'.pcard small'};
const expectedPart = (key,scene) => key==='modal' ? !!scene.action : key==='focus' ? !scene.action : true;

async function captureWeb() {
  const require = createRequire(import.meta.url);
  const {chromium} = require(process.env.PLAYWRIGHT_MODULE || 'playwright-core');
  const systemChrome = process.platform==='win32' ? path.join(process.env.ProgramFiles || 'C:/Program Files','Google/Chrome/Application/chrome.exe') : '';
  const executablePath = process.env.CHROME_PATH || (existsSync(systemChrome) ? systemChrome : undefined);
  const server = await createServer({root,configFile:false,cacheDir:path.join(output,'.vite'),logLevel:'error',server:{host:'127.0.0.1',port:0,watch:null}});
  let browser;
  try {
    await server.listen();
    browser=await chromium.launch({headless:true,executablePath,args:['--enable-unsafe-swiftshader']});
    const url=server.resolvedUrls.local[0]+'?visual-audit';
    for (const size of manifest.sizes) for (const lang of manifest.languages) {
      const [width,height]=size.split('x').map(Number);
      const context=await browser.newContext({viewport:{width,height},deviceScaleFactor:1,reducedMotion:'reduce'});
      await context.addInitScript(seed=>{
        // Seed procedural scene decoration before any module is evaluated.
        Math.random=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296;};
        localStorage.setItem('ldt_themefx','0');
      },manifest.seed);
      const page=await context.newPage();
      page.on('pageerror',error=>console.error('Browser:',error.message));
      page.on('console',message=>{if(message.type()==='error')console.error(message.text());});
      try {
        await page.goto(url,{waitUntil:'domcontentloaded',timeout:120000});
        await page.waitForFunction(()=>window.loadVisualScene && window.__game?.office?.debug?.stage,null,{timeout:120000});
        await page.evaluate(()=>window.__game.office.setQuality('low',false));
        const folder=path.join(output,'web',size,lang); await fs.mkdir(folder,{recursive:true});
        for (const scene of manifest.scenes) {
          const save=await json(path.join(fixtures,scene.save));
          const rng=await page.evaluate(([save,scene,lang])=>window.loadVisualScene(save,scene,lang),[save,scene,lang]);
          await page.waitForFunction(()=>!window.__game.office.busy,null,{timeout:120000});
          await page.evaluate(async()=>{
            await document.fonts.ready;
            await Promise.all([...document.images].map(image=>image.decode().catch(()=>{})));
            await new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(done)));
          });
          const {boxes,anchors,fonts}=await page.evaluate(([selectors,textSelectors])=>{
            const stage=window.__game.office.debug.stage;
            const anchors=[[0,0,0],[4,2,0],[0,2,4]].map(x=>{const p=new stage.THREE.Vector3(...x).project(stage.cam);return [(1+p.x)/2,(1-p.y)/2];});
            const boxes=Object.fromEntries(Object.entries(selectors).map(([name,selector])=>{
              const r=document.querySelector(selector)?.getBoundingClientRect();
              return [name,r?[r.x,r.y,r.width,r.height]:null];
            }));
            const fonts=Object.fromEntries(Object.entries(textSelectors).map(([key,selector])=>{
              const el=document.querySelector(selector);
              return [key,el?parseFloat(getComputedStyle(el).fontSize)*el.currentCSSZoom:null];
            }));
            return {boxes,anchors,fonts};
          },[parts,bodyText]);
          if(!boxes.top || !boxes.left || !boxes.right || !!boxes.modal!==!!scene.action) throw Error('Missing web layout '+scene.id);
          const file=path.join(folder,scene.id);
          await page.screenshot({path:file+'.png',animations:'disabled',timeout:90000});
          const baseline=await measure(file+'.png',size);
          // Render the actual HUD on transparency, keeping the layout and backdrop filters.
          const mask=await page.screenshot({omitBackground:true,animations:'disabled',
            style:'html,body { background:transparent !important } #scene { visibility:hidden !important }'});
          const alpha=await sharp(mask).ensureAlpha().extractChannel(3).raw().toBuffer();
          let visible=0;
          for(const a of alpha) if(a<=limits.maxUiAlpha) visible++;
          await write(file+'.json',{fixture:fingerprint,month:save.t,rng,boxes,anchors,fonts,
            sceneVisible:visible/alpha.length,baseline,errors:[]});
          console.log('Web',size,lang,scene.id,'brightness',baseline.brightness.toFixed(3),'saturation',baseline.saturation.toFixed(3));
        }
        const scene=manifest.scenes[0],save=await json(path.join(fixtures,scene.save));
        await page.evaluate(([s,c,l])=>{
          window.loadVisualScene(s,c,l);
          const before=window.__game.S.ap;
          document.querySelector('[data-a="act:code"]').click();
          if(window.__game.S.ap!==before-1 || document.querySelector('.veil') || !document.querySelector('.toast.change-notice'))
            throw Error('Basic action did not settle inline');
        },[save,scene,lang]);
        await page.waitForSelector('.toast.change-notice',{state:'detached',timeout:6000});
      } finally { await context.close(); }
    }
  } finally { await browser?.close(); await server.close(); }
}

// All metrics are in [0,1]. Region error is mean absolute sRGB channel error
// per corresponding pixel, so moving a bright object counts even if the two
// regional means coincide. Luma uses Rec.709 weights on displayed sRGB.
async function measure(file,size) {
  const {data,info}=await sharp(file).toColourspace('srgb').removeAlpha().raw().toBuffer({resolveWithObject:true});
  if(info.width+'x'+info.height!==size || info.channels!==3)throw Error('Wrong PNG format: '+file);
  let brightness=0,saturation=0;
  for(let i=0;i<data.length;i+=3){
    const r=data[i],g=data[i+1],b=data[i+2],max=Math.max(r,g,b);
    brightness+=(.2126*r+.7152*g+.0722*b)/255;
    saturation+=max?(max-Math.min(r,g,b))/max:0;
  }
  const count=info.width*info.height;
  return {brightness:brightness/count,saturation:saturation/count};
}

async function compare(size,lang,scene) {
  const [w,h]=size.split('x').map(Number);
  const files=['web','unity'].map(source=>path.join(output,source,size,lang,scene.id));
  const [web,unity]=await Promise.all(files.map(f=>json(f+'.json')));
  const scores=await Promise.all(files.map(f=>measure(f+'.png',size)));
  const checks=[],errors=[...(web.errors||[]),...(unity.errors||[])];
  function check(name,value,limit){
    checks.push({name,value,limit,pass:Number.isFinite(value)&&value<=limit});
  }
  const audit=await json(path.join(output,'unity',size,lang,'capture.json')).catch(()=>({}));
  if(web.fixture!==fingerprint || audit.fixture!==fingerprint || audit.lighting!=='current' || !audit.sweepPassed)
    errors.push('Fixture mismatch, lighting mismatch or incomplete visibility/traffic sweep',...(audit.observations||[]).filter(line=>/missing=[1-9]|intersections=[1-9]|FAILED/.test(line)));
  if(web.month!==scene.month || unity.month!==scene.month || unity.rng!==web.rng)errors.push('Different save month or RNG state');
  for(const key of ['brightness','saturation'])check(key,Math.abs(scores[0][key]-scores[1][key]),limits[key]);
  for(const [name,[x,y,width,height]] of Object.entries(limits.regions)){
    const crop={left:Math.floor(w*x),top:Math.floor(h*y),width:Math.floor(w*width),height:Math.floor(h*height)};
    const [a,b]=await Promise.all(files.map(f=>sharp(f+'.png').extract(crop).removeAlpha().raw().toBuffer()));
    let err=0; for(let i=0;i<a.length;i++)err+=Math.abs(a[i]-b[i]);
    check(name+'.rgb',err/(a.length*255),limits.regionRgb);
  }
  check("camera.projection",Math.max(...web.anchors.flatMap((p,i)=>p.map((v,j)=>Math.abs(v-unity.anchors[i][j])))),limits.camera);
  const zoom=Math.min(1.3,w/1280,h/720);
  for(const key of Object.keys(parts)){
    const a=web.boxes[key],b=unity.boxes[key];
    if(!expectedPart(key,scene) && !a && !b)continue;
    if(!a || !b || !expectedPart(key,scene)){errors.push('Unexpected or missing '+key+' bounds');continue;}
    const [position,size]=limits.boxes[key];
    for(const [i,axis] of ['x','y','width','height'].entries()){
      const reference=a[2+i%2];
      const tolerance=limits.boxFloorPx*zoom+reference*(i<2?position:size);
      check(key+'.'+axis+' (px)',Math.abs(a[i]-b[i]),tolerance);
    }
  }
  for(const key of Object.keys(bodyText)){
    const a=web.fonts?.[key], b=unity.fonts?.[key];
    if(!expectedPart(key==='choice' || key==='dialog'?'modal':key,scene) && a==null && b==null) continue;
    if(!(a>0 && b>0)){errors.push('Missing '+key+' font sample');continue;}
    check('font.'+key+' (relative difference)',Math.abs(b/a-1),limits.fontRatioError);
  }
  for(const [source,capture] of [['web',web],['unity',unity]])
    if(!(typeof capture.sceneVisible==='number' && capture.sceneVisible>=0 && capture.sceneVisible<=1))
      errors.push('Missing or invalid '+source+' UI alpha measurement');
  check('visible scene (fraction)',Math.abs(web.sceneVisible-unity.sceneVisible),limits.sceneVisible);
  const pass=errors.length===0&&checks.every(row=>row.pass);
  const label=html(scene.id+' · '+size+' · '+lang);
  const title=Buffer.from(`<svg width="${2*w}" height="40" xmlns="http://www.w3.org/2000/svg"><rect width="100%" height="100%" fill="#171c26"/><g fill="${pass?'white':'#ff7878'}" font-family="sans-serif" font-size="22"><text x="14" y="28">Web · ${label}</text><text x="${w+14}" y="28">Unity · ${label}</text></g></svg>`);
  const pair=path.join('pairs',size+'-'+lang+'-'+scene.id+'.png');
  await sharp({create:{width:2*w,height:h+40,channels:3,background:'#171c26'}}).composite([
    {input:title,left:0,top:0},...files.map((file,i)=>({input:file+'.png',left:i*w,top:40}))]).png().toFile(path.join(output,pair));
  return {size,lang,scene:scene.id,pass,pair,sceneVisible:{web:web.sceneVisible,unity:unity.sceneVisible},fonts:{web:web.fonts,unity:unity.fonts},observations:audit.observations||[],web:scores[0],unity:scores[1],boxes:{web:web.boxes,unity:unity.boxes},checks,errors};
}

await fs.mkdir(output,{recursive:true});console.log(output);
if(!comparing){
  if(existsSync(path.join(output,'web')))throw Error('Choose a new capture directory');
  await captureWeb();
  if(webOnly)process.exit(0);
  const child=spawnSync(process.execPath,[path.join(root,'tools/unity/run.mjs'),'visual-shots',path.join(output,'unity')],{stdio:'inherit'});
  if(child.error)console.error(child.error);
  if(child.status!==0)process.exitCode=1;
}
await fs.mkdir(path.join(output,'pairs'),{recursive:true});
const rows=[];
for(const size of manifest.sizes)for(const lang of manifest.languages)for(const scene of manifest.scenes){
  try{rows.push(await compare(size,lang,scene));}
  catch(error){rows.push({size,lang,scene:scene.id,pass:false,errors:[error.message],checks:[]});}
}
await write(path.join(output,'report.json'),{thresholds:limits,rows});
const blocks=rows.map(row=>`<section><h2 class="${row.pass?'':'fail'}">${html(row.scene)} · ${row.size} · ${row.lang} · ${row.pass?'PASS':'FAIL'}</h2>${row.pair?`<a href="${row.pair}"><img src="${row.pair}"></a>`:''}<p class="fail">${row.errors.map(html).join('<br>')}</p><table><tr><th>Metric</th><th>Difference</th><th>Limit</th></tr>${row.checks.map(c=>`<tr class="${c.pass?'':'fail'}"><td>${html(c.name)}</td><td>${c.value.toFixed(4)}</td><td>${c.limit}</td></tr>`).join('')}</table></section>`);
await fs.writeFile(path.join(output,'report.html'),'<!doctype html><meta charset="utf-8"><title>Visual parity</title><style>body{font:16px system-ui;margin:2em}img{width:100%}.fail{color:#ac1325;font-weight:bold}td,th{text-align:left;padding:2px 16px}</style>'+blocks.join(''));
console.log(rows.filter(r=>r.pass).length+'/'+rows.length,'visual pairs passed. '+path.join(output,'report.html'));
if(rows.some(r=>!r.pass))process.exitCode=1;
