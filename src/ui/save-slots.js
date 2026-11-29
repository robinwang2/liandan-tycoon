import * as game from '../game/engine.js';
import { deleteSlot, manualSlots, slotKey } from '../game/save-slots.js';
import { officeName, REGIONS } from '../data/defs.js';
import { playerName } from '../data/player-names.js';
import { getLang } from '../i18n/index.js';
import { text } from '../data/text.js';
import { logoSVG } from './logos.js';

const esc = value => String(value ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const label = id => id ? text('slots.manual', { 号:id }) : text('slots.auto');
const btn = (key, cmd) => `<button class="btn sm" data-a="slot:${cmd}">${esc(text(key))}</button>`;
export function slotMenu(root, current, checkpoint, resume, close) {
  let rows, message = '', pending;
  function preview(row) {
    const s = row.state, co = s.co;
    const logo = logoSVG(co.logo, /^#[a-f\d]{6}$/i.test(co.brand) ? co.brand : '#ff6b4a', 48);
    const when = Date.parse(row.info.savedAt);
    return `<div class="slot-preview">${logo}<div><b>${esc(playerName(s,'coName'))}</b>
      <small>${esc(text('slots.turn',{日期:game.dateStr(s.t),月:s.t,地区:REGIONS[co.region].name}))}</small>
      <small>${esc(text('slots.details',{现金:game.money(s,s.cash),估值:game.money(s,game.valuation(s)),档:co.office}))} · ${esc(officeName(s))}</small>
      <small>${row.legacy ? esc(text('slots.legacy'))+' · ' : ''}${esc(Number.isFinite(when) ? new Date(when).toLocaleString(getLang()==='en'?'en-US':'zh-CN') : text('slots.unknown'))}</small></div></div>`;
  }
  function draw() {
    rows = Array.from({length:manualSlots()+1},(_,id)=>game.inspectSlot(id));
    root.innerHTML = `<div class="veil"><section class="settings panel slot-panel"><h2>${esc(text('slots.title'))}</h2>
      <div role="status">${esc(message)}</div>${rows.map((row,id)=>{
        let body;
        try { body = row.status === 'ready' ? preview(row) : esc(text('slots.'+row.status)); }
        catch { row.status = 'corrupt'; body = esc(text('slots.corrupt')); }
        const valid = row.status === 'ready', writable = valid || row.status === 'empty';
        return `<article><b>${esc(label(id))}</b>${body}<div class="row">
          ${valid ? btn('slots.load','load:'+id)+btn('slots.export','export:'+id) : ''}
          ${id && writable ? (current ? btn('slots.save','save:'+id) : '')+btn('slots.import','import:'+id) : ''}
          ${row.raw != null ? btn('slots.delete','delete:'+id) : ''}</div></article>`;
      }).join('')}${btn('ui.back','back')}</section></div>`;
    if (pending) {
      root.innerHTML = `<div class="veil"><section class="settings panel"><h2>${esc(text(pending.op==='delete'?'slots.remove':'slots.overwrite',{槽:label(pending.id)}))}</h2>
        ${btn('slots.ok','confirm')} ${btn('ui.back','cancel')}</section></div>`;
    }
  }
  async function command(op, index) {
    const id = Number(index), row = rows[id];
    try {
      message = '';
      if (op === 'back') return close();
      if (op === 'cancel') { pending = null; return draw(); }
      if (op === 'load') return resume(row);
      if (op === 'export') {
        const url = URL.createObjectURL(new Blob([row.raw],{type:'application/json'}));
        const a = document.createElement('a'); a.href = url; a.download = slotKey(id)+'.json'; a.click();
        setTimeout(()=>URL.revokeObjectURL(url),1000); return;
      }
      if (op === 'import') {
        const input = document.createElement('input'); input.type = 'file'; input.accept = '.json,application/json';
        input.onchange = async () => {
          try {
            const raw = await input.files[0].text(), imported = game.inspectFile(raw);
            if (imported.status !== 'ready') message = text('slots.'+imported.status);
            else if (row.status === 'ready') pending = {op,id,previous:row.raw,raw};
            else { game.importSlot(id,raw,row.raw); message = text('slots.saved'); }
          } catch { message = text('slots.io'); }
          draw();
        };
        input.click(); return;
      }
      if (op !== 'confirm' && (op === 'delete' || row.status === 'ready')) {
        pending = {op,id,previous:row.raw}; return draw();
      }
      const target = pending || {op,id,previous:row.raw}; pending = null;
      if (target.op === 'delete') deleteSlot(target.id,target.previous);
      else {
        if (target.op === 'import') game.importSlot(target.id,target.raw,target.previous);
        else {
          const {resume,notice} = checkpoint();
          game.saveSlot(target.id,current,target.previous,resume,undefined,notice);
        }
        message = text('slots.saved');
      }
    } catch (err) {
      message = text('slots.'+(['old','future','corrupt'].includes(err.message)?err.message:'io'));
    }
    draw();
  }
  draw();
  return { command, draw, escape: () => command(pending ? 'cancel' : 'back') };
}
