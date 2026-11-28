import { monthlyFocus } from '../src/game/advice.js';
import { finishFocus } from '../src/game/monthly-focus.js';
import { advanceTutorial, dismissTip, currentTip } from '../src/ui/tutorial.js';
import { P } from '../src/data/defs.js';
import { act, call, drain } from './bot.mjs';

// Every voluntary move is the target of the displayed card. Events use the existing clean dialog policy.
export function playFocusMonth(S) {
  advanceTutorial(S);
  while (currentTip(S)) dismissTip(S);
  for (let h; !S.over && (h = monthlyFocus(S));) {
    if (h.act) {
      const ap = S.ap;
      if (!act(S, h.act, false)) throw Error('Unavailable focus: ' + h.target);
      // Choosing the free/cancel option is an explicit skip, not a completed action.
      finishFocus(S, S.ap === ap ? h.id : h.target);
    } else {
      const [verb, arg, value] = h.target.split(':');
      if (verb === 'hire') {
        const result = call('hire', S, [arg]);
        if (!result || result.err) throw Error('Unavailable recruit: ' + arg);
      } else if (verb === 'push') call('pushProject', S, [arg]);
      else if (verb === 'pol') call('setPolicy', S, [arg, value]);
      else if (verb === 'gpu') {
        const step = Math.max(P['ui.gpuStepMin'], Math.round(call('quota', S) * P['ui.gpuStep']));
        call('setGpu', S, [S.gpu + step]);
      } else throw Error('Unknown focus: ' + h.target);
      finishFocus(S, h.target);
    }
  }
  if (!S.over) { call('endMonth', S); drain(S, null, false); }
}
