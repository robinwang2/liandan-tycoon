// Shared by both web renderers and the Unity office mesh exporter.
export function buildTrainingCluster(k, root) {
  const casing = k.group(), lights = k.group();
  const led = k.mat('#68f4eb', { glow: '#36d9dc', glowK: 0.35, rough: 0.35 });
  k.box(2.18, 0.12, 1.12, '#303e50', casing, 0, 0.06, 0);
  for (const x of [-0.70, 0, 0.70]) {
    k.box(0.64, 1.7, 0.94, '#233345', casing, x, 0.97, 0);
    k.box(0.55, 1.52, 0.04, '#101c28', casing, x, 0.97, 0.48);
    for (let row = 0; row < 8; row++) {
      const y = 0.34 + row * 0.17;
      k.box(0.35, 0.045, 0.035, '#577084', casing, x - 0.05, y, 0.51);
      k.box(0.06, 0.045, 0.035, led, lights, x + 0.20, y, 0.51);
    }
    k.box(0.59, 0.045, 0.10, led, lights, x, 1.84, 0.39);
  }
  const shell = k.bake ? k.bake(casing) : casing;
  const indicators = k.bake ? k.bake(lights) : lights;
  indicators.name = 'status-lights';
  root.add(shell, indicators);
  return { g: root, led, shell, indicators };
}

export function updateCluster(cluster, light, capability, release = 0) {
  const load = capability + release * 1.5;
  cluster.led.emissiveIntensity = 0.35 + 2.8 * load;
  light.intensity = 0.4 + 5 * load;
}
