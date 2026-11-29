import { markSpecial, unmark } from '../game/save-slots.js';
import { getLang } from '../i18n/index.js';
import { perform } from '../game/actions.js';
import { nextDialog, choose } from '../game/engine.js';

// Rebuild live callbacks on a detached pre-command state, then bring shell-owned
// fields (consumed FX, tutorial, focus, CEO journal) up to the saved instant.
export function restoreDialog(saved, checkpoint) {
  const state = unmark(structuredClone(checkpoint.before)), action = checkpoint.action;
  const view = dialogView(state, action ? s => perform(s,action)?.dialog : nextDialog, action);
  let dialog = view.original, result = null;
  for (const index of checkpoint.choices) {
    const choice = choose(state,dialog,index);
    if (!choice) throw Error('corrupt');
    view.selected(index,choice);
    if (choice.dialog) dialog = choice.dialog;
    else result = choice;
  }
  if (!dialog || state.rs !== saved.rs) throw Error('corrupt');
  for (const key of Object.keys(state)) if (!Object.hasOwn(saved,key)) delete state[key];
  for (const [key,value] of Object.entries(saved)) {
    if (JSON.stringify(state[key],markSpecial) !== JSON.stringify(value,markSpecial) || !Object.hasOwn(state,key)) state[key] = value;
  }
  return {state,view,dialog,result};
}

// Keep live callbacks on the real game. Recreate only the view on a private
// snapshot (including its PRNG) so switching never applies enter/choice effects twice.
export function dialogView(state, create, action = '') {
  const snapshot = JSON.stringify(state,markSpecial), language = getLang(), choices = [];
  const original = create(state);
  let dialog = original, result = null, translated, originalLanguage = true;
  return {
    original,
    checkpoint: () => ({ before: JSON.parse(snapshot), action, choices: [...choices] }),
    selected(index, response) {
      choices.push(index); result = response; originalLanguage &&= getLang() === language;
      if (response.dialog) { dialog = response.dialog; result = null; }
      translated = undefined;
    },
    read() {
      if (getLang() === language && originalLanguage) return { dialog, result };
      if (translated?.lang === getLang()) return translated;
      const copy = unmark(JSON.parse(snapshot));
      let view = create(copy), outcome = null;
      for (const index of choices) {
        outcome = choose(copy, view, index);
        if (outcome?.dialog) { view = outcome.dialog; outcome = null; }
      }
      return translated = { lang: getLang(), dialog: view, result: outcome };
    },
  };
}
