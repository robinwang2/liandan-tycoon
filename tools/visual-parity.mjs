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
const retiredTerm = new RegExp(await json(path.join(fixtures,'rebrand-pattern.json')), 'i');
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
  product:'.widgets .furnace + .w',ticker:'.bottom .ticker',save:'.slot-entry',modal:'.veil .pdx, .veil .settings, .veil .dip-modal, .endc',
  pop:'.pop',toast:'.toast',lift:'.lift',
  titleHeading:'.title h1',titleButtons:'.title .tbtns',titlePrimary:'.title .btn.go',titleFine:'.title .fine',
  wizardPanel:'.wizard',wizardSteps:'.wizard .wsteps',wizardFoot:'.wizard .wfoot',wizardNext:'.wizard .wfoot .btn.big'};
const titleParts = new Set(['titleHeading','titleButtons','titlePrimary','titleFine']);
const wizardParts = new Set(['wizardPanel','wizardSteps','wizardFoot','wizardNext']);
const metaParts = new Set(['wizardPanel','wizardSteps','wizardFoot']);
const bodyText = {action:'.act .bd small',rank:'.lb .nm small',focus:'.focus-card p',ticker:'.ticker span',dialog:'.pdx-text',choice:'.pcard small',
  titleFine:'.title .fine',titleButton:'.title .tbtns > .btn[data-a="slots"]',
  wizardStep:'.wizard .wsteps span',wizardCard:'.wizard .wbody small'};
const titleFonts = new Set(['titleFine','titleButton']);
const wizardFonts = new Set(['wizardStep','wizardCard']);
const hudText = {action:'.act .bd b',cash:'.top .chip b',company:'.lb .nm b',month:'.turn .next'};
const modalText = {choice:'.pcard b'};
const pdxText = {title:'.pdx h2'};
const settingsText = {title:'.settings h2'};
const endcText = {title:'.endc h1'};
const metaText = {heading:'.wizard .wbody h2',points:'.wizard .wsteps .mp'};
const titleText = {title:'.title h1',start:'.title .btn.go'};
const wizardText = scene => scene.step===5
  ? {heading:'.wizard .wbody h2',start:'.wizard .wfoot .btn.big'}
  : {heading:'.wizard .wbody h2',next:'.wizard .wfoot .btn.big'};
const isTitle = scene => scene.screen==='title';
const isWizard = scene => scene.screen==='wizard';
const isMeta = scene => scene.screen==='meta';
const isEnding = scene => scene.screen==='prelude' || scene.screen==='end';
const isCards = scene => scene.action==='sprint' || !!scene.draft;
const isLocalPdx = scene => ['menu','next','focus-prompt'].includes(scene.hook) || !!scene.hook?.startsWith('fire:');
const isSettingsOrSlots = scene => scene.hook==='settings' || scene.hook==='slots';
const isDiplomacy = scene => scene.hook==='diplomacy';
const hasDialog = scene => !!(scene.action || scene.event || scene.draft);
const hasModal = scene => hasDialog(scene) || isLocalPdx(scene) || isSettingsOrSlots(scene) || isDiplomacy(scene) || isEnding(scene);
const hasHud = scene => !isTitle(scene) && !isWizard(scene) && !isMeta(scene) && !isEnding(scene) && scene.hook!=='slots';
const isBoardHud = scene => hasHud(scene) && !hasModal(scene) && (!scene.rtab || scene.rtab==='board');
const hasFocusOcc = scene => hasHud(scene) && !hasModal(scene) && !scene.who && scene.hook!=='tutor-tip' && scene.id!=='office-lift';
const headingsFor = scene => {
  if (isTitle(scene)) return titleText;
  if (isWizard(scene)) return wizardText(scene);
  if (isMeta(scene)) return metaText;
  if (isEnding(scene)) return endcText;
  if (isCards(scene)) return modalText;
  if (hasDialog(scene) || isLocalPdx(scene)) return pdxText;
  if (isSettingsOrSlots(scene)) return settingsText;
  if (isDiplomacy(scene)) return {title:'.dip-title'};
  return Object.fromEntries(Object.entries(hudText).filter(([k]) =>
    (k!=='action' || scene.ltab!=='ideo') && (k!=='company' || !scene.rtab || scene.rtab==='board')));
};
const expectedPart = (key,scene) => {
  if (isTitle(scene)) return titleParts.has(key);
  if (isWizard(scene)) return wizardParts.has(key);
  if (isMeta(scene)) return metaParts.has(key);
  if (titleParts.has(key) || wizardParts.has(key)) return false;
  if (key==='modal') return hasModal(scene);
  if (key==='pop') return !!scene.who;
  if (key==='toast') return scene.hook==='toast-change' || scene.hook==='toast-month';
  if (key==='lift') return scene.id==='office-lift';
  if (!hasHud(scene)) return false;
  if (key==='save') return scene.hook!=='settings';
  if (key==='focus') return !hasModal(scene) && scene.hook!=='tutor-tip';
  return true;
};
const expectedFont = (key,scene) => {
  if (isTitle(scene)) return titleFonts.has(key);
  if (isWizard(scene) || isMeta(scene)) return wizardFonts.has(key);
  if (titleFonts.has(key) || wizardFonts.has(key)) return false;
  if (key==='choice') return isCards(scene);
  if (key==='dialog') return hasDialog(scene) || isLocalPdx(scene);
  if (!hasHud(scene)) return false;
  if (key==='action') return scene.ltab!=='ideo';
  if (key==='rank') return !scene.rtab || scene.rtab==='board';
  if (key==='focus') return !hasModal(scene) && !scene.patch && !scene.hook && !scene.ltab && !scene.rtab;
  return expectedPart(key, scene);
};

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
          const save=scene.save ? await json(path.join(fixtures,scene.save)) : null;
          const rng=await page.evaluate(([save,scene,lang])=>window.loadVisualScene(save,scene,lang),[save,scene,lang]);
          await page.waitForFunction(()=>!window.__game.office.busy,null,{timeout:120000});
          await page.evaluate(async()=>{
            await document.fonts.ready;
            await Promise.all([...document.images].map(image=>image.decode().catch(()=>{})));
            await new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(done)));
          });
          const {boxes,anchors,fonts,headings,focusOcclusion}=await page.evaluate(([selectors,textSelectors,headingSelectors,measureFocus])=>{
            const {stage,city}=window.__game.office.debug;
            const anchors=[[0,0,0],[4,2,0],[0,2,4]].map(x=>{const p=new stage.THREE.Vector3(...x).project(stage.cam);return [(1+p.x)/2,(1-p.y)/2];});
            const boxes=Object.fromEntries(Object.entries(selectors).map(([name,selector])=>{
              const r=document.querySelector(selector)?.getBoundingClientRect();
              return [name,r?[r.x,r.y,r.width,r.height]:null];
            }));
            const fonts=Object.fromEntries(Object.entries(textSelectors).map(([key,selector])=>{
              const el=document.querySelector(selector);
              return [key,el?parseFloat(getComputedStyle(el).fontSize)*el.currentCSSZoom:null];
            }));
            const headings={};
            for(const [key,selector] of Object.entries(headingSelectors)){
              const el=document.querySelector(selector);
              // Exclude adjacent icon, metric key and recommendation badge.
              const node=el && [...el.childNodes].find(n=>n.nodeType===Node.TEXT_NODE && n.textContent.trim());
              if(!node)throw Error('Missing web heading '+key);
              const range=document.createRange();
              range.selectNodeContents(node);
              const r=range.getBoundingClientRect();
              headings[key]={box:[r.x,r.y,r.width,r.height],weight:Number(getComputedStyle(el).fontWeight)};
            }
            let focusOcclusion=null;
            if(measureFocus){
              const THREE=stage.THREE,renderer=stage.renderer,scene3=stage.scene,cam=stage.cam,cityRoot=city.root;
              const W=256,H=144,rt=new THREE.WebGLRenderTarget(W,H,{depthBuffer:true,stencilBuffer:false});
              const greenMat=new THREE.MeshBasicMaterial({color:0x00ff00,vertexColors:false,toneMapped:false});
              const redMat=new THREE.MeshBasicMaterial({color:0xff0000,vertexColors:false,toneMapped:false});
              const saved=[],focus=[],occluders=[],hidden=[];
              const isUnder=(obj,anc)=>{for(let c=obj;c;c=c.parent)if(c===anc)return true;return false;};
              const hasDrop=obj=>{for(let c=obj;c;c=c.parent)if(c.userData?.drop)return true;return false;};
              scene3.traverse(obj=>{
                if(!obj.visible)return;
                if(obj.isSprite || obj.isLineSegments || obj.renderOrder===-10 || obj.layers.mask===(1<<1)){
                  hidden.push(obj); obj.visible=false; return;
                }
                if(!obj.isMesh)return;
                const mat=obj.material;
                if(!mat || mat.transparent || (mat.opacity!=null && mat.opacity<0.99) || mat.depthWrite===false){
                  hidden.push(obj); obj.visible=false; return;
                }
                const rec={obj,mat,vis:obj.visible,instCol:obj.isInstancedMesh?obj.instanceColor:undefined};
                saved.push(rec);
                if(obj.isInstancedMesh)obj.instanceColor=null;
                if(isUnder(obj,cityRoot) || hasDrop(obj))occluders.push(rec);
                else focus.push(rec);
              });
              const prevRT=renderer.getRenderTarget(),prevTM=renderer.toneMapping,prevFog=scene3.fog,prevBg=scene3.background;
              const prevClear=renderer.getClearColor(new THREE.Color()),prevAlpha=renderer.getClearAlpha();
              try{
                renderer.toneMapping=THREE.NoToneMapping;
                scene3.fog=null; scene3.background=null;
                renderer.setClearColor(0x000000,1);
                renderer.setRenderTarget(rt);
                const p1=new Uint8Array(W*H*4),p2=new Uint8Array(W*H*4);
                for(const r of focus){r.obj.material=greenMat;r.obj.visible=true;}
                for(const r of occluders){r.obj.visible=false;}
                renderer.clear(); renderer.render(scene3,cam);
                renderer.readRenderTargetPixels(rt,0,0,W,H,p1);
                for(const r of occluders){r.obj.material=redMat;r.obj.visible=true;}
                renderer.clear(); renderer.render(scene3,cam);
                renderer.readRenderTargetPixels(rt,0,0,W,H,p2);
                let focusPx=0,occPx=0;
                for(let i=0;i<p1.length;i+=4){
                  if(p1[i+1]>128 && p1[i]<64){
                    focusPx++;
                    if(p2[i]>128 && p2[i+1]<64)occPx++;
                  }
                }
                focusOcclusion=focusPx>0?occPx/focusPx:0;
              }finally{
                for(const r of saved){r.obj.material=r.mat;r.obj.visible=r.vis;if(r.obj.isInstancedMesh)r.obj.instanceColor=r.instCol;}
                for(const o of hidden)o.visible=true;
                renderer.setRenderTarget(prevRT);
                renderer.toneMapping=prevTM;
                renderer.setClearColor(prevClear,prevAlpha);
                scene3.fog=prevFog; scene3.background=prevBg;
                greenMat.dispose(); redMat.dispose(); rt.dispose();
              }
            }
            return {boxes,anchors,fonts,headings,focusOcclusion};
          },[parts,bodyText,headingsFor(scene),hasFocusOcc(scene)]);
          const nonHud = isTitle(scene) || isWizard(scene) || isMeta(scene);
          const missingLayout = isTitle(scene)
            ? (!boxes.titleHeading || !boxes.titleButtons || !boxes.titlePrimary || !boxes.titleFine)
            : isWizard(scene)
              ? (!boxes.wizardPanel || !boxes.wizardSteps || !boxes.wizardFoot || !boxes.wizardNext)
              : isMeta(scene)
                ? (!boxes.wizardPanel || !boxes.wizardSteps || !boxes.wizardFoot)
                : !hasHud(scene)
                  ? !boxes.modal
                  : (!boxes.top || !boxes.left || !boxes.right || !!boxes.modal!==hasModal(scene));
          if(missingLayout)
            throw Error('Missing web layout '+scene.id);
          const visibleText = await page.locator('#ui').innerText();
          const hit = visibleText.match(retiredTerm);
          if (hit) throw Error('Retired term in web HUD: ' + hit[0]);
          if (lang === 'en' && isBoardHud(scene) && !scene.patch && !scene.hook && scene.save === 'garage-january.json') {
            const headline = await page.locator('.ticker span').first().innerText();
            if (headline !== '🏠 Juniper AI opens for business in Bay Area. First office: Garage.')
              throw Error('Unexpected English headline: ' + headline);
          }
          const actualMonth = await page.evaluate(() => window.__game.S?.t ?? 0);
          const file=path.join(folder,scene.id);
          await page.screenshot({path:file+'.png',animations:'disabled',timeout:90000});
          const baseline=await measure(file+'.png',size);
          // Render the actual HUD on transparency, keeping the layout and backdrop filters.
          const mask=await page.screenshot({omitBackground:true,animations:'disabled',
            style:'html,body { background:transparent !important } #scene { visibility:hidden !important }'});
          const alpha=await sharp(mask).ensureAlpha().extractChannel(3).raw().toBuffer();
          let visible=0;
          for(const a of alpha) if(a<=limits.maxUiAlpha) visible++;
          await write(file+'.json',{fixture:fingerprint,month:nonHud?0:actualMonth,rng,boxes,anchors,fonts,headings,
            sceneVisible:visible/alpha.length,focusOcclusion,baseline,errors:[]});
          console.log('Web',size,lang,scene.id,'brightness',baseline.brightness.toFixed(3),'saturation',baseline.saturation.toFixed(3),...(focusOcclusion==null?[]:['focusOcclusion',(focusOcclusion*100).toFixed(1)+'%']));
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

// Measure painted pixels, so changing the font face, opacity or antialiasing
// affects the result even if the declared text color stays the same.
async function lumaRange(file,box,w,h) {
  if(!Array.isArray(box) || box.length!==4 || !box.every(Number.isFinite))throw Error('Missing text bounds');
  const [x,y,width,height]=box;
  const left=Math.ceil(x),top=Math.ceil(y),right=Math.floor(x+width),bottom=Math.floor(y+height);
  if(left<0 || top<0 || right>w || bottom>h || right<=left || bottom<=top)throw Error('Invalid text bounds');
  const pixels=await sharp(file).extract({left,top,width:right-left,height:bottom-top}).toColourspace('srgb').removeAlpha().raw().toBuffer();
  const luma=[];
  for(let i=0;i<pixels.length;i+=3)luma.push((.2126*pixels[i]+.7152*pixels[i+1]+.0722*pixels[i+2])/255);
  luma.sort((a,b)=>a-b);
  return [.05,.95].map(q=>luma[Math.floor((luma.length-1)*q)]);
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
    if(!expectedPart(key,scene)){
      if(!isEnding(scene) && scene.hook!=='settings' && scene.hook!=='tutor-tip' && (a || b))
        errors.push('Unexpected or missing '+key+' bounds');
      continue;
    }
    if(!a || !b){errors.push('Unexpected or missing '+key+' bounds');continue;}
    const [position,size]=limits.boxes[key];
    for(const [i,axis] of ['x','y','width','height'].entries()){
      const reference=a[2+i%2];
      const tolerance=limits.boxFloorPx*zoom+reference*(i<2?position:size);
      check(key+'.'+axis+' (px)',Math.abs(a[i]-b[i]),tolerance);
    }
  }
  for(const key of Object.keys(bodyText)){
    const a=web.fonts?.[key], b=unity.fonts?.[key];
    if(!expectedFont(key,scene)){
      if(!hasModal(scene) && scene.hook!=='tutor-tip' && !isEnding(scene) && (a!=null || b!=null))
        errors.push('Missing '+key+' font sample');
      continue;
    }
    if(!(a>0 && b>0)){errors.push('Missing '+key+' font sample');continue;}
    check('font.'+key+' (relative difference)',Math.abs(b/a-1),limits.fontRatioError);
  }
  const typography={};
  for(const key of Object.keys(headingsFor(scene))){
    const a=web.headings?.[key], b=unity.headings?.[key];
    if(!a || !b){errors.push('Missing '+key+' heading sample');continue;}
    const ends=await Promise.all([a,b].map((s,i)=>lumaRange(files[i]+'.png',s.box,w,h)));
    const [webLuma,unityLuma]=ends.map(pair=>pair[key==='month' || key==='start'?0:1]);
    typography[key]={webLuma,unityLuma,webWeight:a.weight,unityWeight:b.weight};
    check('text.'+key+'.foreground luma',Math.abs(webLuma-unityLuma),limits.foregroundLuma);
    check('text.'+key+'.weight shortfall',Math.max(0,Math.min(700,a.weight)-b.weight),0);
  }
  if(isBoardHud(scene)){
    const portraits=Object.entries(unity.portraits??{});
    if(!portraits.length)errors.push('Missing visible CEO portrait samples');
    for(const [id,box] of portraits){
      const [shadow,highlight]=await lumaRange(files[1]+'.png',box,w,h);
      if(highlight-shadow<.12)errors.push('Blank or low-detail CEO portrait: '+id);
    }
  }
  for(const [source,capture] of [['web',web],['unity',unity]])
    if(!(typeof capture.sceneVisible==='number' && capture.sceneVisible>=0 && capture.sceneVisible<=1))
      errors.push('Missing or invalid '+source+' UI alpha measurement');
  check('visible scene (fraction)',Math.abs(web.sceneVisible-unity.sceneVisible),limits.sceneVisible);
  if(hasFocusOcc(scene)){
    for(const [source,capture] of [['web',web],['unity',unity]]){
      if(!(typeof capture.focusOcclusion==='number' && capture.focusOcclusion>=0 && capture.focusOcclusion<=1))
        errors.push('Missing or invalid '+source+' focus occlusion measurement');
      else check('focusOcclusion.'+source,capture.focusOcclusion,limits.focusOcclusion);
    }
  }
  const pass=errors.length===0&&checks.every(row=>row.pass);
  const label=html(scene.id+' · '+size+' · '+lang);
  const title=Buffer.from(`<svg width="${2*w}" height="40" xmlns="http://www.w3.org/2000/svg"><rect width="100%" height="100%" fill="#171c26"/><g fill="${pass?'white':'#ff7878'}" font-family="sans-serif" font-size="22"><text x="14" y="28">Web · ${label}</text><text x="${w+14}" y="28">Unity · ${label}</text></g></svg>`);
  const pair=path.join('pairs',size+'-'+lang+'-'+scene.id+'.png');
  await sharp({create:{width:2*w,height:h+40,channels:3,background:'#171c26'}}).composite([
    {input:title,left:0,top:0},...files.map((file,i)=>({input:file+'.png',left:i*w,top:40}))]).png().toFile(path.join(output,pair));
  return {size,lang,scene:scene.id,pass,pair,typography,sceneVisible:{web:web.sceneVisible,unity:unity.sceneVisible},focusOcclusion:{web:web.focusOcclusion,unity:unity.focusOcclusion},fonts:{web:web.fonts,unity:unity.fonts},observations:audit.observations||[],web:scores[0],unity:scores[1],boxes:{web:web.boxes,unity:unity.boxes},checks,errors};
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
