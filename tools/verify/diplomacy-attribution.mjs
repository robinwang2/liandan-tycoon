// Re-run the current engine with diplomacy initialization removed at new game and migration.
import { execFileSync } from 'node:child_process';
import { registerHooks } from 'node:module';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const engine = new URL('../../src/game/engine.js', import.meta.url).href;
const parity = new URL('../parity.mjs', import.meta.url);
const directory = mkdtempSync(join(tmpdir(), 'liandan-attribution-'));
try {
  const baseline = join(directory, 'old-768.json');
  writeFileSync(baseline, execFileSync('git', ['show', '3ebae61:tools/verify/baseline-768.json']));
  registerHooks({ load(url, ctx, next) {
    const result = next(url, ctx);
    if (url !== engine) return result;
    const source = String(result.source), call = '  initDiplomacy(S);';
    if (source.split(call).length !== 3) throw Error('Check the new-game and migration hooks');
    return {...result, source: source.replaceAll(call, '')};
  }});
  process.argv = [process.execPath, fileURLToPath(parity), 'check', baseline];
  await import(parity);
} finally { rmSync(directory, {recursive:true, force:true}); }
