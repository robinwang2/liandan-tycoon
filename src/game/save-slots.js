import { P, REGIONS, TRACKS, ROUTES, ENDINGS, STAGES, ROLES } from '../data/defs.js';

export const manualSlots = () => P['save.manualSlots'];
export function slotKey(id) {
  if (!Number.isInteger(id) || id < 0 || id > manualSlots()) throw new RangeError('slot');
  return id === 0 ? 'ldt_save_v1' : 'ldt_slot_' + id;
}

const object = value => value !== null && typeof value === 'object' && !Array.isArray(value);
const records = 'founder co policies flags seen cd last streak stats'.split(' ');
const lists = 'staff cands dirt perks feats temp rivals sched q fxq log hist ach'.split(' ');
const numbers = 't rs cash equity ap stage users E gpu quotaBase uid quality hype rep morale reg bubble fake gpuBase raiseBoost exposed exposedCrime apiIdx'.split(' ');
function playable(s) {
  return records.every(k => object(s[k])) && lists.every(k => Array.isArray(s[k]))
    && numbers.every(k => Number.isFinite(s[k])) && Number.isInteger(s.rs) && Number.isInteger(s.t) && s.t >= 1
    && Number.isInteger(s.stage) && s.stage >= 0 && s.stage < STAGES.length
    && [...s.staff,...s.cands].every(p => object(p) && Object.hasOwn(ROLES,p.role) && Number.isFinite(p.salary))
    && (!s.projects || (Array.isArray(s.projects) && s.projects.every(object)))
    && (!s.chains || object(s.chains)) && (!s.focus || (object(s.focus) && object(s.focus.seen)))
    && (!s.tut || (object(s.tut) && object(s.tut.open) && Array.isArray(s.tut.queue)))
    && typeof s.ownModel === 'boolean' && (s.model == null || object(s.model))
    && s.rivals.length > 0 && s.rivals.every(r => object(r) && typeof r.id === 'string')
    && typeof s.co.name === 'string' && Object.hasOwn(REGIONS, s.co.region) && Object.hasOwn(TRACKS, s.co.track)
    && Object.hasOwn(ROUTES, s.co.route) && Array.isArray(s.founder.traits) && object(s.founder.attrs)
    && ['staff','cands','rivals','q','dirt','temp','sched'].every(k => s[k].every(object))
    && (!s.over || (object(s.settled) && Object.hasOwn(ENDINGS,s.over.id)));
}

const specials = {undefined, NaN, Infinity, '-Infinity':-Infinity, '-0':-0};
export function markSpecial(key, value) {
  if (value === undefined || typeof value === 'number' && (!Number.isFinite(value) || Object.is(value,-0)))
    return { $js:Object.is(value,-0) ? '-0' : String(value) };
  return value;
}
export function unmark(value) {
  if (object(value) && Object.hasOwn(value,'$js') && Object.hasOwn(specials,value.$js)) return specials[value.$js];
  if (value && typeof value === 'object') for (const k of Object.keys(value)) value[k] = unmark(value[k]);
  return value;
}
// Check JSON values, independent of indentation, key order and Unicode escaping.
// Both runtimes feed FNV-1a UTF-16 code units and little-endian IEEE doubles.
function checksum(root) {
  let hash = 2166136261;
  const bits = new DataView(new ArrayBuffer(8));
  function unit(n) { hash = Math.imul(hash ^ n,16777619); }
  function string(s) { unit(s.length); for (let i=0;i<s.length;i++) unit(s.charCodeAt(i)); }
  function walk(v) {
    if (v === null) unit(0);
    else if (typeof v === 'boolean') unit(v ? 1 : 2);
    else if (typeof v === 'string') { unit(3); string(v); }
    else if (typeof v === 'number') {
      unit(4); bits.setFloat64(0,v || 0,true);
      for (let i=0;i<8;i++) unit(bits.getUint8(i));
    } else if (Array.isArray(v)) { unit(5); unit(v.length); v.forEach(walk); }
    else {
      const keys = Object.keys(v).sort();
      unit(6); unit(keys.length);
      for (const key of keys) { string(key); walk(v[key]); }
    }
  }
  walk(root);
  return (hash >>> 0).toString(16).padStart(8,'0');
}
// Keep the v1 JSON visible to older readers. Only the fields JSON cannot
// represent need a path in the optional metadata.
export function encodeSlot(state, info) {
  const special = [];
  const path = [];
  function visit(value) {
    const marker = markSpecial('',value);
    if (marker !== value && marker?.$js) special.push([...path,marker.$js]);
    else if (value && typeof value === 'object')
      for (const k of Object.keys(value)) { path.push(k); visit(value[k]); path.pop(); }
  }
  visit(state);
  const disk = JSON.parse(JSON.stringify({...state,_slot:special.length ? {...info,special} : info}));
  disk._slot.checksum = checksum(disk);
  return JSON.stringify(disk);
}
function restoreSpecial(state, paths) {
  for (const parts of paths) {
    if (!Array.isArray(parts) || parts.length < 2 || !parts.every(k => typeof k === 'string')) throw Error();
    const kind = parts.at(-1), key = parts.at(-2);
    if (!Object.hasOwn(specials,kind) || parts.some(k => ['__proto__','constructor','prototype'].includes(k))) throw Error();
    let target = state;
    for (const k of parts.slice(0,-2)) {
      if (!Object.hasOwn(target,k)) throw Error();
      target = target[k];
    }
    if (!object(target) && !Array.isArray(target)) throw Error();
    if (Array.isArray(target) && (!/^(0|[1-9]\d*)$/.test(key) || +key >= target.length)) throw Error();
    target[key] = specials[kind];
  }
}

export function decodeSlot(raw, migrate) {
  if (raw === null) return { status: 'empty', raw };
  try {
    const state = JSON.parse(raw);
    if (!Number.isInteger(state?.v)) throw Error();
    if (state.v !== 1) return { status: state.v < 1 ? 'old' : 'future', raw };

    const info = state._slot ?? {};
    if (Object.hasOwn(info,'checksum')) {
      const expected = info.checksum;
      delete info.checksum;
      if (expected !== checksum(state)) throw Error();
    }
    delete state._slot;
    if (info.special) restoreSpecial(state,info.special);
    if (!playable(state)) throw Error();
    if (info.notice && (!object(info.notice) || (info.notice.chips && (!Array.isArray(info.notice.chips) || !info.notice.chips.every(object))))) throw Error();
    if (!object(info) || (info.resume && (!object(info.resume) || !playable(info.resume.before)
      || typeof info.resume.action !== 'string' || !Array.isArray(info.resume.choices)
      || !info.resume.choices.every(Number.isInteger)))) throw Error();
    return { status: 'ready', legacy: !info.savedAt, state: migrate(state), info, raw };
  } catch { return { status: 'corrupt', raw }; }
}
export function readSlot(id, migrate) {
  try { return decodeSlot(localStorage.getItem(slotKey(id)), migrate); }
  catch { return { status: 'io' }; }
}

// Compare the exact bytes the player saw before confirming a replacement.
export function replaceSlot(id, raw, previous, migrate) {
  const now = readSlot(id, migrate);
  if (now.raw !== previous || !['empty','ready'].includes(now.status)) throw Error(now.status);
  localStorage.setItem(slotKey(id), raw);
}
export function deleteSlot(id, previous) {
  const key = slotKey(id);
  if (localStorage.getItem(key) !== previous) throw Error('changed');
  localStorage.removeItem(key);
}
