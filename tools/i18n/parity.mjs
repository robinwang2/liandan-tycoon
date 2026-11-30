import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import * as G from '../../src/game/engine.js';
import * as A from '../../src/game/actions.js';
import { getLang, setLang, tr, units } from '../../src/i18n/index.js';
import { dialogView } from '../../src/ui/dialog-view.js';
import { rivalLogText } from '../../src/game/rival-ceo.js';
import { seeded } from '../parity/operations.mjs';
import { mkSetup, setups } from '../bot.mjs';

if (!process.argv.includes('--worker')) {
  const run = lang => execFileSync(process.execPath, [fileURLToPath(import.meta.url), '--worker'], { env: { ...process.env, LDT_LANG: lang }, encoding: 'utf8' });
  const baseline = run('zh');
  assert.deepEqual(run('en').trim().split('\n'), baseline.trim().split('\n'));
  for (const start of ['zh', 'en']) {
    setLang(start);
    const game = G.newGame({ ...mkSetup(setups[0], 'clean'), region: 'bay', route: 'model', name: '叉AI', coName: '第一性原理', modelName: '太上', autoNames: 6 }, {});
    const byte = G.rivalOf(game, 'bytejump');
    assert.deepEqual([byte.name, byte.model, game.co.modelName], ['字跳', '豆沙包', '太上']);
    const saved = JSON.stringify(game);
    for (const lang of ['en', 'zh', 'en']) {
      setLang(lang);
      const rows = G.board(game), en = lang === 'en';
      assert.deepEqual(rows.filter(row => !row.me).map(row => row.name).sort(), (en
        ? ['OpenBI', 'Misanthropic', 'Goggle DeepMine', 'CrossAI', 'DeepSlack', 'ByteHop']
        : ['OpenBI', '厌世智能', 'Goggle 深矿', '叉AI', '深度摸鱼', '字跳']).sort());
      assert.equal(rows.find(row => row.id === byte.id).model, `${en ? 'Bean Bun' : '豆沙包'}-${byte.ver}`);
      assert.equal(G.fmt(game, '{co}|{me}|{model}|{rival}', { rival: byte.id }), en ? 'First Principles|叉AI|High Sage-1|ByteHop' : '第一性原理|叉AI|太上-1|字跳');
      assert.equal(rivalLogText(game, game.log[0]), en
        ? '🏠 First Principles opens for business in Bay Area. First office: Garage.'
        : '🏠 第一性原理 在湾区的车库里成立了。');
      assert.equal(JSON.stringify(game), saved);
    }
    const copy = JSON.parse(saved);
    copy.flags.autoNames = 0;
    assert.equal(G.fmt(copy, '{co}|{model}'), '第一性原理|太上-1');
    const oldPlan = { msg: '🚀 第一性原理 的「登月计划」立项：大模型历3年3月前达到月收入 $123万。' };
    assert.equal(rivalLogText(copy, oldPlan), '🚀 第一性原理 launches a Moonshot: reach Monthly revenue of $1.23M by Mar, Year 3.');
    delete copy.flags.autoNames; // 中英切换前的旧存档：随机池里的名字也按随机名翻译
    assert.equal(G.fmt(copy, '{co}|{model}'), 'First Principles|High Sage-1');
    Object.assign(copy.co, { name: '自己起的名', modelName: '自研' }); copy.model.name = '自研-1';
    assert.equal(G.fmt(copy, '{co}|{model}'), '自己起的名|自研-1');
    byte.next = 1;
    G.endMonth(game);
    assert.ok(game.log.some(entry => entry.msg.includes(`ByteHop drops Bean Bun-${byte.ver}`)));
  }
  console.log('Names: both starting languages, raw save values, repeated switches, custom names and rival news passed.');
  setLang('zh');
  const state = G.newGame(mkSetup(setups[0], 'clean'), {}), view = dialogView(state, G.nextDialog);
  const title = view.original.title, before = JSON.stringify(state);
  setLang('en'); assert.equal(view.read().dialog.id, view.original.id); assert.notEqual(view.read().dialog.title, title);
  setLang('zh'); assert.equal(view.read().dialog.title, title); assert.equal(JSON.stringify(state), before);
  const index = view.original.options.findIndex(option => !option.disabled);
  const result = G.choose(state, view.original, index); view.selected(index, result);
  const after = JSON.stringify(state); setLang('en'); view.read(); setLang('zh'); view.read(); assert.equal(JSON.stringify(state), after);
  console.log('Live dialog: toggling before and after a choice preserves the complete state and PRNG.');
  console.log(`${setups.length} seeded complete games: every step matches (state, identifiers, RNG and endings).`);
} else {
  assert.equal(getLang(), process.env.LDT_LANG);
  assert.equal(G.money({ co: { region: 'bay' } }, 123.4), getLang() === 'en' ? '$1.23M' : '$123万');
  assert.equal(G.money({ co: { region: 'sz' } }, -100000), getLang() === 'en' ? '-¥1B' : '-¥10.0亿');
  assert.equal(units('123.4万 / 2 亿'), getLang() === 'en' ? '1.23M / 200M' : '123.4万 / 2 亿');
  assert.equal(G.dateStr(27), getLang() === 'en' ? 'Mar, Year 3' : '三年3月');
  assert.equal(G.dateStr(1), getLang() === 'en' ? 'Jan, Year 1' : '元年1月');
  assert.equal(G.dateStr(72), getLang() === 'en' ? 'Dec, Year 6' : '六年12月');
  assert.equal(tr('UNLISTED_TEST_VALUE'), 'UNLISTED_TEST_VALUE');
  const prose = new Set(['name', 'modelName', 'boss', 'model', 'desc', 'text', 'msg', 'note', 'staffName', 'title', 'label']);
  for (const [seed, setup] of setups.entries()) {
    Math.random = seeded(76361 + seed);
    const state = G.newGame(mkSetup(setup, 'clean'), {}), hash = createHash('sha256');
    const record = tag => hash.update(tag + JSON.stringify(state, (key, value) => typeof value === 'string' && prose.has(key) ? '<text>' : value));
    const drain = first => {
      let dialog = first || G.nextDialog(state);
      while (dialog) {
        const enabled = dialog.options.flatMap((option, index) => option.disabled ? [] : [index]);
        const index = enabled[Math.floor(Math.random() * enabled.length)];
        record(JSON.stringify([dialog.id, dialog.kind, enabled, index, dialog.options.map(option => [option.side, option.card?.id])]));
        const result = G.choose(state, dialog, index); record('choose'); dialog = result?.dialog || G.nextDialog(state);
      }
    };
    record('new'); drain();
    while (!state.over && state.t <= 75) {
      for (let count = 0; state.ap && count < 5; count++) {
        const options = A.ACTIONS.filter(action => (!action.show || action.show(state)) && !A.actionState(state, action).why);
        if (!options.length) break;
        const action = options[Math.floor(Math.random() * options.length)], result = A.perform(state, action.id);
        record(action.id); drain(result?.dialog);
      }
      G.endMonth(state); record('month'); drain();
    }
    assert.ok(state.over); console.log(seed, state.over.id, state.t, hash.digest('hex'));
  }
}
