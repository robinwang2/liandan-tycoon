import * as THREE from 'three';
import { createCity, loopPos, trafficLane } from '../../src/scene3a/city.js';
import { startKind } from '../../src/scene3a/office.js';
import { transform } from './office-mesh.mjs';

const round = value => Math.round(value * 1e6) / 1e6;

// Sample the web rounded rectangle at uniform travel distances, including the seam.
function lane(a, b, radius) {
  const length = 4 * (a + b - 2 * radius) + 2 * Math.PI * radius;
  const count = Math.ceil(length / .4), points = [];
  for (let i = 0; i <= count; i++) {
    const [x, z, yaw] = loopPos(i % count * length / count, a, b, radius);
    points.push(...[x, -z, -yaw * 180 / Math.PI].map(v => +v.toFixed(4)));
  }
  return { length, halfDepth:b, points };
}

export function streetSnapshot(kit, props, art, region, level, district, L, store) {
  const stage = {
    scene: new THREE.Scene(),
    st: { az: Math.PI / 4, el: .6, mode: 'play' },
    onFrame() { return () => {}; },
  };

  // Preserve every ring 1-2 building upper group intact with its cutaway metadata
  // so Unity drives dynamic camera-angle occlusion at runtime instead of baking one angle.
  const allCutaways = [];
  const city = createCity(stage, {
    ...kit,
    bake(group) {
      if (group.userData.cutaway) allCutaways.push({ group, meta: group.userData.cutaway });
      return group;
    },
  }, props, art);
  city.build({ region, level, L, hood: startKind(region, district), detail: 0 });

  const root = city.root;
  root.traverse(node => {
    if (node.isBatchedMesh) node.visible = false;
  });
  root.updateMatrixWorld(true);

  // Keep the full first ring around the office in all 4 directions so 360-degree
  // orbit and min-zoom framing stay complete without exporting distant rings.
  const limit = level >= 5 ? 56 : 50;
  const nearby = p => Math.abs(p.x) < limit && Math.abs(p.z) < limit;
  const cutawayGroups = [];
  for (const entry of allCutaways) {
    const { x, z, r, h, baseY } = entry.meta;
    if (Math.abs(x) - r >= limit || Math.abs(z) - r >= limit) continue;
    entry.group.updateMatrixWorld(true);
    cutawayGroups.push({
      group: entry.group,
      meta: { x: round(x), z: round(z), r: round(r), h: round(h), baseY: round(baseY) },
    });
  }

  const position = new THREE.Vector3(), quat = new THREE.Quaternion(), scale = new THREE.Vector3();
  const matrix = new THREE.Matrix4(), tint = new THREE.Color();
  const expanded = [], treeCutaways = [], crownModels = new Map();
  // At web detail 0 only the four ring-road vehicles are direct prop children.
  // Parked vehicles belong to the baked street and stay where the web placed them.
  const cars = root.children.filter(n => n.userData.placement);
  if (cars.length !== 4) throw Error('City ring traffic changed');
  for (const car of cars) car.removeFromParent();
  const pedestrians = root.children.filter(n => n.isInstancedMesh && n.instanceColor &&
    ['CapsuleGeometry', 'SphereGeometry'].includes(n.geometry.type));
  if (pedestrians.length !== 2) throw Error('City pedestrian meshes changed');
  const walkers = Array.from({length:pedestrians[0].count}, (_,i) => {
    const person = new THREE.Group();
    for (const batch of pedestrians) {
      const mat = batch.material.clone();
      batch.getColorAt(i, tint); mat.color.multiply(tint);
      const mesh = new THREE.Mesh(batch.geometry, mat);
      mesh.position.y = batch.geometry.type === 'CapsuleGeometry' ? .45 : 1;
      person.add(mesh);
    }
    return store.model(person);
  });
  for (const batch of pedestrians) batch.removeFromParent();
  const hx = L.W / 2 + 3.4, hz = L.D / 2 + 3.4;
  const lanes = [0,1].map(index => { const {a,b,radius}=trafficLane(hx,hz,index); return lane(a,b,radius); });
  for (const off of [0,.5,1]) lanes.push(lane(hx+8.8+off,hz+8.8+off,1.2));
  root.traverse(node => {
    if (node.isBatchedMesh) return;
    if (node.isInstancedMesh) {
      node.visible = false;
      const crownVariant = node.userData.treeCrown;
      for (let i = 0; i < node.count; i++) {
        node.getMatrixAt(i, matrix);
        matrix.premultiply(node.matrixWorld);
        if (!nearby(position.setFromMatrixPosition(matrix))) continue;
        let mat = node.material;
        let tintHex = 'ffffff';
        if (node.instanceColor) {
          node.getColorAt(i, tint);
          tintHex = tint.getHexString();
          mat = mat.clone();
          mat.color.multiply(tint);
        }
        if (crownVariant != null) {
          const cacheKey = `${crownVariant}:${tintHex}`;
          let modelKey = crownModels.get(cacheKey);
          if (!modelKey) {
            const unit = new THREE.Mesh(node.geometry, mat);
            modelKey = store.model(unit);
            crownModels.set(cacheKey, modelKey);
          }
          matrix.decompose(position, quat, scale);
          treeCutaways.push({
            kind: 'tree',
            model: '',
            x: round(position.x),
            z: round(position.z),
            r: round(2.2 * scale.x),
            h: round(.18 + 4.8 * scale.y),
            baseY: round(.18 + 2.2 * scale.y),
            items: [{ id: 'canopy', seed: i, resource: '', model: modelKey, ...transform(matrix) }],
          });
          continue;
        }
        const mesh = new THREE.Mesh(node.geometry, mat);
        matrix.decompose(mesh.position, mesh.quaternion, mesh.scale);
        expanded.push(mesh);
      }
    } else if (node.isMesh || node.userData.placement) {
      if (!nearby(node.getWorldPosition(position))) node.visible = false;
    }
  });
  for (const mesh of expanded) root.add(mesh);
  root.updateMatrixWorld(true);
  const local = row => Math.abs(row.x)-row.w/2 < limit && Math.abs(row.z)-row.d/2 < limit;
  const lotR = round(root.userData.lotR || Math.hypot(hx, hz));
  return { root, cars, walkers, lanes, lotR, cutawayGroups, treeCutaways, obstacles: root.userData.obstacles.filter(local), grove: root.userData.grove.filter(local), dispose: () => city.destroy() };
}
