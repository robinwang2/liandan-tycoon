import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';

const file = name => readFileSync(new URL(name,import.meta.url),'utf8').replaceAll('\r\n','\n');
export function fixtureId() {
  const raw=file('scenes.json'), manifest=JSON.parse(raw);
  const hash=createHash('sha256').update(raw);
  for(const save of new Set(manifest.scenes.map(scene=>scene.save).filter(Boolean))) hash.update(file(save));
  return hash.digest('hex');
}
