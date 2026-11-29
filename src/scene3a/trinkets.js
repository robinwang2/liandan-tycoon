// 工位小饰品：按员工 UID 与在岗月份用独立哈希随机流确定性生成（不消耗规则随机数）。
// 网页 src/scene3a/office.js 与 Unity OfficeTrinkets.cs 共用同一套参数（美术.xlsx -> art.json）与算法。
import ART from '../data/tables/art.json' with { type: 'json' };

// 桌面 5 个固定槽位（Three.js 桌组局部坐标：桌面 1.50 × 0.75，顶面 y = 0.74）。
// 全部避开三种显示器模式（含屏幕、底座、线缆）、笔记本、键盘、鼠标垫、员工手臂及可选台灯（-0.55, +0.17）。
export const DESK_SLOTS = [
  { x: 0.64, z: 0.27 },   // 0: 镜头侧右角
  { x: -0.64, z: -0.22 }, // 1: 员工侧左角
  { x: 0.64, z: -0.22 },  // 2: 员工侧右角
  { x: -0.17, z: 0.28 },  // 3: 镜头侧显示器背板前左中
  { x: 0.64, z: 0.02 },   // 4: 右侧中段
];
export const DESK_TOP_Y = 0.74;   // 桌面顶面相对桌组原点高度（单层世界 y = 0.06 + 0.74 = 0.80）
export const DESK_SEAT_DZ = 0.68; // 桌组中心 z 相对员工座位 z 的偏移（Three.js 为 +0.68，Unity 为 -0.68）

export const TRINKET_CFG = ART.TRINKET_CFG || { monthlyOdds: 0.35, maxCount: 5, prefBoost: 2.2 };
export const TRINKET_POOL = ART.TRINKETS || [];

export function hash32(text) {
  let h = 2166136261 >>> 0;
  for (let i = 0; i < text.length; i++) {
    h = (h ^ text.charCodeAt(i)) >>> 0;
    h = Math.imul(h, 16777619) >>> 0;
  }
  return h;
}

export function mix32(x) {
  let h = x >>> 0;
  h = (h ^ (h >>> 16)) >>> 0;
  h = Math.imul(h, 0x7feb352d) >>> 0;
  h = (h ^ (h >>> 15)) >>> 0;
  h = Math.imul(h, 0x846ca68b) >>> 0;
  h = (h ^ (h >>> 16)) >>> 0;
  return h;
}

function slotOrder(baseHash) {
  const order = DESK_SLOTS.map((_, i) => i);
  for (let i = order.length - 1; i > 0; i--) {
    const h = mix32((baseHash ^ Math.imul(i + 1, 0x9e3779b1)) >>> 0);
    const j = Math.floor((h / 4294967296) * (i + 1));
    const tmp = order[i]; order[i] = order[j]; order[j] = tmp;
  }
  return order;
}

function itemWeight(item, region, track, quirk, prefBoost) {
  let w = Number(item.weight) || 0;
  if (w <= 0) return 0;
  if (item.region && region && item.region === region) w *= prefBoost;
  if (item.track && track && item.track === track) w *= prefBoost;
  if (item.quirk && quirk && item.quirk === quirk) w *= prefBoost;
  return Math.max(1, Math.floor(w * 1000 + 0.5));
}

function pickWeighted(candidates, region, track, quirk, prefBoost, seed) {
  let total = 0;
  const weights = new Array(candidates.length);
  for (let i = 0; i < candidates.length; i++) {
    const w = itemWeight(candidates[i], region, track, quirk, prefBoost);
    weights[i] = w;
    total += w;
  }
  if (total <= 0) return candidates[0];
  let target = Math.floor((seed / 4294967296) * total);
  for (let i = 0; i < candidates.length; i++) {
    target -= weights[i];
    if (target < 0) return candidates[i];
  }
  return candidates[candidates.length - 1];
}

// 计算某名员工在 month 月时桌面应摆放的小饰品列表。
// 返回 [{ id, prop, scale, slot, x, z, yawDeg, yawRad, seed }]
export function deskTrinketsFor(person, ctx = {}, pool = TRINKET_POOL, cfg = TRINKET_CFG) {
  if (!person || !person.id || !pool.length) return [];
  const month = ctx.month | 0;
  const since = person.since == null ? month : (person.since | 0);
  const months = month - since;
  const maxCount = Math.min(DESK_SLOTS.length, Math.max(0, (cfg.maxCount ?? 5) | 0));
  const odds = Number(cfg.monthlyOdds ?? 0.35);
  const prefBoost = Number(cfg.prefBoost ?? 2.2);
  if (months <= 0 || maxCount <= 0 || odds <= 0) return [];

  const region = ctx.region || '';
  const track = ctx.track || '';
  const quirk = person.quirk || '';
  const baseHash = hash32('trinket:' + person.id);
  const chosen = [];
  const usedIds = new Set();

  for (let m = 1; m <= months && chosen.length < maxCount; m++) {
    const calMonth = since + m;
    const rollHash = mix32((baseHash ^ Math.imul(calMonth, 0x9e3779b1) ^ 0x51a7c3d5) >>> 0);
    if (rollHash / 4294967296 >= odds) continue;
    const unused = pool.filter(item => !usedIds.has(item.id) && (Number(item.weight) || 0) > 0);
    const candidates = unused.length ? unused : pool.filter(item => (Number(item.weight) || 0) > 0);
    if (!candidates.length) break;
    const pickHash = mix32((baseHash ^ Math.imul(calMonth, 0x85ebca6b) ^ 0x2c1b3c6d) >>> 0);
    const item = pickWeighted(candidates, region, track, quirk, prefBoost, pickHash);
    chosen.push({ item, calMonth });
    usedIds.add(item.id);
  }

  if (!chosen.length) return [];
  const slots = slotOrder(baseHash);
  return chosen.map(({ item, calMonth }, i) => {
    const slot = slots[i];
    const pos = DESK_SLOTS[slot];
    const jitterHash = mix32((baseHash ^ Math.imul(slot + 1, 0x45d9f3b) ^ 0x165667b1) >>> 0);
    const jitterDeg = ((jitterHash / 4294967296) * 2 - 1) * 20;
    const yawDeg = (Number(item.yaw) || 0) + jitterDeg;
    const seed = mix32((baseHash ^ Math.imul(calMonth, 0x27d4eb2d)) >>> 0) % 5;
    return {
      id: item.id,
      prop: item.prop,
      scale: Number(item.scale) || 1,
      slot,
      x: pos.x,
      z: pos.z,
      yawDeg,
      yawRad: yawDeg * Math.PI / 180,
      seed,
    };
  });
}
