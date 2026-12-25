// 每个行动、页签、仪表属于哪一步
const ACT_KEY = { code: 'start', sprint: 'product', release: 'model', furnace: 'model', paper: 'model', beg: 'model', sweep: 'model', headhunt: 'team', teambuild: 'team', pie: 'team', office: 'team', raise: 'cap', roadshow: 'cap', ipo: 'cap', selfdev: 'cap', subsidy: 'cap', lobby: 'policy', hype: 'pr', ads: 'pr', goodpr: 'pr', sellcourse: 'pr', navy: 'dirt', fakeusers: 'dirt', wash: 'dirt', digdirt: 'dirt' };
const LTAB_KEY = { rd: 'start', team: 'team', cap: 'cap', pr: 'pr', ops: 'model', ideo: 'cap' };
const RTAB_KEY = { board: 'model', diplomacy: 'model', chain: 'chain', team: 'team', safe: 'dirt', perks: 'perks', fin: 'product', log: 'team' };
const GAUGE_KEY = { hype: 'pr', rep: 'pr', morale: 'team', reg: 'policy', bubble: 'cap', dirt: 'dirt' };
const CHIP_KEY = { cash: 'start', val: 'cap', users: 'start', rank: 'model', equity: 'cap' };

export const isOpen = (S, key) => !S.tut?.on || !!S.tut.open[key];
export const actOpen = (S, id) => isOpen(S, ACT_KEY[id] || 'start');
export const ltabOpen = (S, id) => isOpen(S, LTAB_KEY[id]);
export const rtabOpen = (S, id) => isOpen(S, RTAB_KEY[id]);
export const gaugeOpen = (S, id) => isOpen(S, GAUGE_KEY[id]);
export const chipOpen = (S, id) => isOpen(S, CHIP_KEY[id]);
export const rightOpen = S => isOpen(S, 'team') || isOpen(S, 'pr');
