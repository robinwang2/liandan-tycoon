import book from '../data/tables/rival_ceo.json' with { type: 'json' };
import { RIVALS } from '../data/defs.js';
import { fill } from '../data/text.js';
import { playerName } from '../data/player-names.js';
import { addDirt, clamp, news, rivalName, rivalOf } from './engine.js';

const rule = k => book.RULES[k].value;
export const dipText = (k, vars = {}) => fill(book.LABELS['dip.' + k].text, vars);
const ids = S => ['player', ...S.rivals.map(r => r.id)];
const key = (a,b) => [a,b].sort().join('/');
const company = (S,id) => id === 'player' ? playerName(S,'coName') : rivalName(rivalOf(S,id));
const bench = (S,id) => (id === 'player' ? S.model : rivalOf(S,id))?.bench ?? 0;
const roles = ['res','biz'];
const treaties = Object.keys(book.TREATIES);
const treeTreaties = treaties.filter(id=>book.TREATIES[id].tree);
const clauses = id => book.TREATIES[id].clauses;
const termsName=term=>clauses(term).map(k=>dipText(k)).join(' · ');
export const treatyDurations=()=>({min:rule('pactShort'),max:rule('pactLong'),default:rule('pactTerm')});
function votes(S,p,actor,target) {
  return p.members.filter(m=>m===actor || hostile(S,m,target) || bench(S,target)>=bench(S,m) ||
    (book.PROFILES[m]?.callout??0) > (book.PROFILES[m]?.open??0));
}
const chief=(S,role)=>S.staff.filter(e=>e.role===role).reduce((a,e)=>!a||e.skill>a.skill?e:a,null);
const money = (S,id) => id === 'player' ? S.cash : rivalOf(S,id).budget ?? rule('initialBudget');
function credit(S,id,n) {
  if (id === 'player') S.cash += n;
  else rivalOf(S,id).budget = clamp(money(S,id) + n, 0, rule('budgetCap'));
}

export function initDiplomacy(S) {
  if (S.diplomacy) return;
  const edges = {};
  for (const [i,a] of S.rivals.entries()) for (const b of S.rivals.slice(i+1))
    edges[key(a.id,b.id)] = {rel:0,trust:0};
  S.diplomacy = {edges,pacts:[],invites:{},bids:[],people:{},guards:{},losses:[],betrayed:{},memory:[],counts:{},playerMonth:0};
}

// Player edges are the original rival records so events, pacts and CEO decisions share one opinion.
function edge(S,a,b) {
  return a === 'player' ? rivalOf(S,b) : b === 'player' ? rivalOf(S,a) : S.diplomacy.edges[key(a,b)];
}
const trust = e => e.trust ?? book.PROFILES[e.id]?.trust ?? 0;
const pactOf = (S,id) => S.diplomacy.pacts.find(p => p.until > S.t && p.members.includes(id));
const hostile = (S,a,b) => edge(S,a,b).rel <= rule('hostileRel') || S.diplomacy.betrayed[key(a,b)] === S.t;
export const allied = (S,a,b) => !hostile(S,a,b) && !!pactOf(S,a)?.members.includes(b) && trust(edge(S,a,b)) >= rule('allyTrust');
function accepts(S,a,b) {
  const e=edge(S,a,b);
  const scrutiny=Math.floor((rivalOf(S,b)?.reg ?? (b==='player'?S.reg:0)) / rule('influenceDiv'));
  return !hostile(S,a,b) && (!e.signed || trust(e)>=rule('allyTrust')) &&
    trust(e)+e.rel+(book.PROFILES[a]?.open ?? 0)-scrutiny>=rule('consentLine');
}
const owner = (S,person) => S.diplomacy.people[person] ?? person.split('.')[0];
const roleOf = person => person.split('.')[1];
function personName(S,k,savedName) {
  const role=roleOf(k), person=k.startsWith('player.') ? S.diplomacy.personnel?.[k] ?? chief(S,role) : null;
  const name=k.startsWith('player.') ? savedName ?? person?.name ?? company(S,'player') : dipText(k);
  return name+' · '+dipText(role);
}
function remember(S,kind,actor,target,action) {
  const d = S.diplomacy;
  d.counts[kind] = (d.counts[kind] ?? 0) + 1;
  const event={t:S.t,kind,actor,target,action};
  const person=action.split('/').find(part=>part.startsWith('player.'));
  if (person) {
    const employee=d.personnel?.[person] ?? chief(S,roleOf(person));
    if (employee) event.name=employee.name;
  }
  d.memory.unshift(event);
  d.memory.length = Math.min(d.memory.length,rule('newsDepth'));
  news(S,diplomaticNews(S,event));
  S.log[0].diplomatic={...event};
}
export function diplomaticNews(S,event) {
  return dipText('record',{公司:company(S,event.actor),行动:describe(S,event.action,event.name),对象:company(S,event.target)});
}

export function describe(S,id,savedName) {
  const [,kind,target,term,duration] = id.split('/');
  if (['breach','retained','hired','secret','cancelBid'].includes(kind)) return dipText(kind);
  if (['counter','raise','train','equity'].includes(kind))
    return dipText(kind,{人选:personName(S,target,savedName),金额:term,股权:rule('equityCost')});
  const vars = {目标:company(S,target)};
  if (kind === 'ally' || kind === 'invite') Object.assign(vars,{条款:termsName(term),期限:duration});
  if (kind === 'block') vars.手段 = dipText(term);
  if (kind === 'poach') vars.人选 = personName(S,term,savedName);
  return dipText(kind,vars);
}

function* choices(S,a,tree,duration) {
  const d = S.diplomacy;
  if (!d || S.over || S.t < rule('dipStart') || (a === 'player' ? d.playerMonth === S.t : !rivalOf(S,a) || rivalOf(S,a).moves?.[S.t])) return;
  const members = ids(S), pact = pactOf(S,a), funds = money(S,a);
  function* offer(path,cost=0) { if (funds >= cost) yield {id:'dip/'+path,cost}; }
  for (const bid of d.bids) {
    if (bid.next !== a || bid.at >= S.t || bid.round >= rule('bidRounds')) continue;
    const amount = bid.price + rule('bidStep');
    yield* offer((a === bid.from ? 'raise/' : 'counter/') + bid.person+'/'+amount,amount);
  }
  for (const b of members) {
    if (b === a) continue;
    const other = pactOf(S,b);
    const invitation = d.invites[b];
    if (a==='player' && !pact && !other && invitation?.until>S.t && accepts(S,b,a))
      yield* offer('accept/'+b);
    if (pact && a==='player' && !other && pact.target!==b && pact.members.length<rule('pactMax') &&
        !pact.approved?.includes(b) && pact.members.every(m=>accepts(S,m,b))) yield* offer('approve/'+b);
    if (!pact && !other && (b!=='player' || !d.invites[a] || d.invites[a].until<=S.t) && accepts(S,b,a) && accepts(S,a,b)) {
      for (const term of (tree || a!=='player'?treeTreaties:treaties)) {
        const lo = tree ? rule('pactTerm') : duration ?? rule('pactShort'), hi = tree || duration!=null ? lo : rule('pactLong');
        if (!Number.isInteger(lo) || lo<rule('pactShort') || hi>rule('pactLong')) continue;
        for (let months=lo; months<=hi; months++) yield* offer((b==='player'?'invite/':'ally/')+b+'/'+term+'/'+months);
      }
    }
    if (!pact && other && other.members[0] === b && other.target !== a && other.members.length < rule('pactMax') &&
        (!other.members.includes('player') || other.approved?.includes(a)) && other.members.every(m => accepts(S,m,a) && accepts(S,a,m))) yield* offer('join/'+b);
    if (pact && !pact.members.includes(b) && clauses(pact.term).includes('embargo') && !pact.target &&
        (!clauses(pact.term).includes('vote') || votes(S,pact,a,b).length>pact.members.length/2) &&
        pact.members.every(m => m === a || allied(S,m,a)))
      for (const method of ['gpu','eco','press']) yield* offer('block/'+b+'/'+method,rule('monthlyFee'));
    if (other?.target === a) {
      yield* offer('bribe/'+b,rule('defectionPrice'));
      if (b === other.members[0]) {
        yield* offer('report/'+b);
        if (accepts(S,b,a)) yield* offer('negotiate/'+b,rule('monthlyFee'));
      }
    }
    // A pre-existing bilateral truce is a binding restriction on the CEO's delegated actions.
    if (b === 'player' && S.ceoContracts?.some(c=>c.kind==='truce' && c.ceo===a && c.from<=S.t && S.t<c.until)) continue;
    for (const origin of members) for (const role of roles) {
      const person = origin+'.'+role;
      if (origin==='player' && b==='player' && !chief(S,role)) continue;
      if (owner(S,person)!==b || d.bids.some(x=>x.person===person)) continue;
      const price = rule('openingBid') + ((d.guards[person] ?? 0)>S.t ? rule('guardPremium') : 0);
      yield* offer('poach/'+b+'/'+person,price);
    }
  }
  if (pact) {
    yield* offer('leave/'+pact.members[0]);
    if (pact.target) yield* offer('trade/'+pact.target);
  }
  if (a === 'player') for (const origin of members) for (const role of roles) {
    const person = origin+'.'+role;
    if (origin==='player' && !chief(S,role)) continue;
    if (owner(S,person)!==a || d.guards[person]>S.t) continue;
    yield* offer('train/'+person,rule('trainingCost'));
    if (S.equity >= rule('equityCost')) yield* offer('equity/'+person);
  }
}

export function diplomaticMenu(S,a,duration) {
  return Array.from(choices(S,a,false,duration), m=>({...m,name:describe(S,m.id)}));
}
export function treeDiplomacy(S,r,roll) {
  if (!S.diplomacy || S.t < rule('dipStart') || roll*100 >= rule('dipChance')) return null;
  const moves = [...choices(S,r.id,true)], profile = book.PROFILES[r.id];
  const leader = ids(S).reduce((a,b)=>bench(S,b)>bench(S,a)?b:a);
  const weights = moves.map(m=>{
    const [,kind,target] = m.id.split('/');
    switch(kind) {
      case 'invite': case 'ally': case 'join': return profile.open + profile.lobby;
      case 'block': return profile.callout * (target===leader ? rule('voteBonus') : 1);
      case 'poach': return profile.poach;
      case 'counter': case 'raise': return rule('relationLimit');
      case 'trade': case 'bribe': return profile.leak;
      default: return 1;
    }
  });
  let ticket = roll*100/rule('dipChance') * weights.reduce((x,y)=>x+y,0);
  return moves.find((_,i)=>(ticket-=weights[i])<0)?.id;
}

function leave(S,p,a) {
  p.members = p.members.filter(m=>m!==a);
  if (p.members.length < rule('pactMin')) p.until = S.t;
}
export function betray(S,a,b) {
  const p = pactOf(S,a);
  if (!p?.members.includes(b) || a===b) return;
  for (const m of ids(S)) if (m!==a) {
    const e=edge(S,a,m);
    e.trust=clamp(trust(e)-rule('betrayalLoss'),-rule('relationLimit'),rule('relationLimit'));
  }
  S.diplomacy.betrayed[key(a,b)] = S.t;
  edge(S,a,b).rel=clamp(edge(S,a,b).rel-rule('betrayalLoss'),-rule('relationLimit'),rule('relationLimit'));
  leave(S,p,a);
  refreshDiplomacy(S);
  remember(S,'breach',a,b,'dip/breach');
}
export function executeDiplomacy(S,a,id,month) {
  if (month !== S.t) return false;
  if (typeof id!=='string') return false;
  const months=id.startsWith('dip/ally/') || id.startsWith('dip/invite/') ? Number(id.split('/')[4]) : undefined;
  let move;
  for (const candidate of choices(S,a,false,months)) if (candidate.id===id) {move=candidate;break;}
  if (!move) return false;
  const [,kind,b,arg,duration] = id.split('/'), d=S.diplomacy, pact=pactOf(S,a);
  credit(S,a,-move.cost);
  if (a === 'player') d.playerMonth=S.t;
  else {
    const r=rivalOf(S,a);
    (r.moves ??= {})[S.t]=id;
    credit(S,a,rule('monthlyIncome'));
  }
  function sign(members,newMember) {
    for (const m of members) {
      const e=edge(S,m,newMember);
      if (!e.signed) e.trust=clamp(trust(e)+rule('signatureTrust'),-rule('relationLimit'),rule('relationLimit'));
      e.signed=true;
    }
  }
  let target=b;
  switch(kind) {
    case 'invite': d.invites[a]={term:arg,months:Number(duration),until:S.t+rule('inviteMonths')}; break;
    case 'approve': (pact.approved ??= []).push(b); break;
    case 'accept': {
      const offer=d.invites[b]; sign([b],a);
      d.pacts.push({members:[b,a],term:offer.term,until:S.t+offer.months}); delete d.invites[b]; break;
    }
    case 'ally':
      sign([a],b); d.pacts.push({members:[a,b],term:arg,until:S.t+Number(duration)}); break;
    case 'join': {
      const p=pactOf(S,b); sign(p.members,a); p.members.push(a); break;
    }
    case 'block': pact.target=b; pact.method=arg;
      if (clauses(pact.term).includes('vote')) {pact.votes=votes(S,pact,a,b);pact.voters=pact.members.length;}
      break;
    case 'bribe': {
      const p=pactOf(S,b), witness=p.members.find(m=>m!==b);
      credit(S,b,move.cost); betray(S,b,witness); break;
    }
    case 'report': case 'negotiate': {
      const p=pactOf(S,b);
      if (kind==='report') for (const m of p.members) pressure(S,m,rule('regulatorLine'));
      delete p.target; delete p.method; delete p.votes; delete p.voters; break;
    }
    case 'trade': case 'leave': {
      target=pact.members.find(m=>m!==a);
      if (kind==='trade') credit(S,a,rule('defectionPrice'));
      if (pact.target) betray(S,a,target); else leave(S,pact,a);
      break;
    }
    case 'poach':
      if (allied(S,a,b)) betray(S,a,b);
      const bid={person:arg,from:a,to:b,high:a,next:b,round:1,price:move.cost,at:S.t};
      if (b==='player' && arg.startsWith('player.')) bid.uid=chief(S,roleOf(arg)).uid;
      d.bids.push(bid); break;
    case 'counter': case 'raise': {
      const bid=d.bids.find(x=>x.person===b);
      target=bid.high; bid.high=a; bid.next=target; bid.round++; bid.at=S.t; bid.price=move.cost; break;
    }
    case 'train': case 'equity':
      target=a; d.guards[b]=S.t+rule('guardMonths');
      if (kind==='equity') S.equity-=rule('equityCost');
      for (const bid of d.bids.filter(x=>x.person===b)) {bid.high=a;bid.round=rule('bidRounds');}
      break;
  }
  refreshDiplomacy(S);
  remember(S,kind,a,target,id);
  return true;
}
function pressure(S,id,n) {
  if (id==='player') S.reg=clamp(S.reg+n,0,rule('relationLimit'));
  else {const r=rivalOf(S,id);r.reg=clamp((r.reg??0)+n,0,rule('relationLimit'));}
}
function participating(S,p) {
  return p.members.filter(a=>p.members.some(b=>a!==b && allied(S,a,b)));
}
export function refreshDiplomacy(S) {
  const d=S.diplomacy;
  if (!d) return;
  d.markets={};
  const market=id=>(d.markets[id] ??= {gpu:0,eco:0});
  for (const p of d.pacts) {
    if (p.until<=S.t) continue;
    const members=participating(S,p);
    if (members.length<rule('pactMin')) continue;
    if (clauses(p.term).includes('lease')) for (const m of members) market(m).gpu-=rule('leaseDiscount');
    if (!p.target || p.method==='press') continue;
    const row=market(p.target);
    row[p.method]=Math.min(rule('blockCap'),row[p.method]+blockPower(S,members));
  }
}
function blockPower(S,members) {
  return Math.min(rule('blockCap'),members.reduce((sum,m)=>sum+rule('memberPower')+Math.floor(Math.max(0,bench(S,m))/rule('powerDiv')),0));
}
export const marketRate=(S,id,method)=>1+(method==='eco'?-1:1)*(S.diplomacy?.markets?.[id]?.[method]??0)/100;
export function settleDiplomacy(S) {
  const d=S.diplomacy;
  if (!d) return;
  d.pacts=d.pacts.filter(p=>p.until>S.t);
  d.losses=d.losses.filter(x=>x.until>S.t);
  for (const p of d.pacts) if (p.target) {
    for (const m of [...p.members]) {
      if (p.until<=S.t || money(S,m)>=rule('monthlyFee')) continue;
      betray(S,m,p.members.find(other=>other!==m));
    }
  }
  refreshDiplomacy(S);
  for (const p of d.pacts) {
    const members=participating(S,p);
    if (members.length<rule('pactMin')) continue;
    if (clauses(p.term).includes('pr')) {
      for (const member of members) {
        const host = member === 'player' ? S : rivalOf(S, member);
        host.hype = clamp(host.hype + rule('prGain'), 0, rule('relationLimit'));
      }
    }
    if (!p.target) continue;
    for (const m of members) {
      credit(S,m,-rule('monthlyFee'));
      if (members.length>=rule('blocWatch')) pressure(S,m,rule('watchGain'));
    }
    if (p.method === 'press') {
      const target = p.target === 'player' ? S : rivalOf(S, p.target);
      const gauge = p.target === 'player' ? 'rep' : 'hype';
      target[gauge] = clamp(target[gauge] - blockPower(S, members), 0, rule('relationLimit'));
    }
  }
  for (const bid of [...d.bids]) {
    if (bid.at>=S.t && bid.round<rule('bidRounds')) continue;
    const won=bid.high===bid.from;
    if (won && bid.uid && !S.staff.some(e=>e.uid===bid.uid)) {
      remember(S,'cancelBid',bid.from,bid.to,'dip/cancelBid');
      d.bids.splice(d.bids.indexOf(bid),1);
      continue;
    }
    if (won) {
      if (bid.uid) {
        const [employee]=S.staff.splice(S.staff.findIndex(e=>e.uid===bid.uid),1);
        (d.personnel ??= {})[bid.person]=employee;
      } else if (bid.from==='player' && d.personnel?.[bid.person]) {
        S.staff.push({...d.personnel[bid.person],since:S.t});delete d.personnel[bid.person];
      }
      d.people[bid.person]=bid.from;
      d.losses.push({id:bid.to,role:roleOf(bid.person),until:S.t+rule('lossMonths')});
      if ((S.rs>>>0)%100<rule('secretChance')) {
        if (bid.from==='player') addDirt(S,'nda'); else pressure(S,bid.from,rule('watchGain'));
        remember(S,'secret',bid.from,bid.to,'dip/secret');
      }
    }
    remember(S,won?'hired':'retained',bid.high,won?bid.to:bid.from,won?'dip/hired':'dip/retained');
    d.bids.splice(d.bids.indexOf(bid),1);
  }
  if (S.t%rule('recoveryPeriod')===0) for (const e of [...Object.values(d.edges),...S.rivals])
    if (trust(e)<(e.signed?rule('allyTrust'):0)) e.trust=trust(e)+rule('acceptRecovery');
}
export function talentBonus(S,id,role) {
  const d=S.diplomacy;
  if (!d || !roles.includes(role)) return 0;
  return rule('talentPower')*(Object.entries(d.people).filter(([p,o])=>o===id && !p.startsWith(id+'.') && roleOf(p)===role).length -
    d.losses.filter(x=>x.id===id && x.role===role && x.until>S.t).length);
}
export const diplomacyRule = k => rule(k);
export const treatyOptions = () => treaties.map(id => ({ id, label: termsName(id) }));

function pactBlockedTarget(S, id) {
  return S.diplomacy?.pacts.some(p => p.until > S.t && p.target === id) ?? false;
}

export function diplomacyOverview(S) {
  const d = S.diplomacy;
  const start = rule('dipStart');
  const unlocked = !!d && !S.over && S.t >= start;
  const actionLeft = unlocked && d.playerMonth !== S.t ? 1 : 0;
  let alliedCount = 0, hostileCount = 0;
  for (const r of S.rivals) {
    if (d && hostile(S, 'player', r.id)) hostileCount++;
    else if (d && allied(S, 'player', r.id)) alliedCount++;
  }
  const activePacts = d ? d.pacts.filter(p => p.until > S.t) : [];
  return {
    unlocked,
    usedThisMonth: !!d && d.playerMonth === S.t,
    dipStart: start,
    actionLeft,
    alliedCount,
    hostileCount,
    pactCount: activePacts.length,
    blockadeCount: activePacts.filter(p => !!p.target).length,
    bidCount: d?.bids.length ?? 0,
  };
}

export function diplomacyGraph(S) {
  const d = S.diplomacy;
  const nodes = [{
    id: 'player',
    name: company(S, 'player'),
    isPlayer: true,
    status: 'player',
    hostile: false,
    allied: false,
    blockaded: pactBlockedTarget(S, 'player'),
    invited: false,
    inPact: !!(d && pactOf(S, 'player')),
  }];
  const edges = [];
  for (const r of S.rivals) {
    const e = edge(S, 'player', r.id);
    const isHostile = d ? hostile(S, 'player', r.id) : e.rel <= rule('hostileRel');
    const isAllied = d ? allied(S, 'player', r.id) : false;
    const status = isHostile ? 'hostile' : isAllied ? 'allied' : 'neutral';
    nodes.push({
      id: r.id,
      name: company(S, r.id),
      isPlayer: false,
      status,
      hostile: isHostile,
      allied: isAllied,
      blockaded: pactBlockedTarget(S, r.id),
      invited: !!(d?.invites?.[r.id]?.until > S.t),
      inPact: !!(d && pactOf(S, r.id)),
      rel: e.rel,
      trust: trust(e),
    });
    edges.push({ a: 'player', b: r.id, status, rel: e.rel, trust: trust(e), dashed: false });
  }
  if (d) {
    for (let i = 0; i < S.rivals.length; i++) {
      for (let j = i + 1; j < S.rivals.length; j++) {
        const a = S.rivals[i].id, b = S.rivals[j].id;
        const status = hostile(S, a, b) ? 'hostile' : allied(S, a, b) ? 'allied' : null;
        if (!status) continue;
        const e = edge(S, a, b);
        edges.push({ a, b, status, rel: e.rel, trust: trust(e), dashed: true });
      }
    }
  }
  return { nodes, edges };
}

export function diplomacyTargetState(S, targetId, duration = rule('pactTerm'), term = treeTreaties[0] || 'compact', blockMethod = 'gpu') {
  const d = S.diplomacy;
  const members = ids(S);
  const funds = money(S, 'player');
  const globalBlock = S.over ? 'over' : !d || S.t < rule('dipStart') ? 'notStarted' : d.playerMonth === S.t ? 'usedThisMonth' : null;
  const pact = d ? pactOf(S, 'player') : null;
  const pactInfo = pact ? {
    leader: pact.members[0],
    members: pact.members.map(m => ({ id: m, name: company(S, m) })),
    clausesText: termsName(pact.term),
    until: pact.until - 1,
    target: pact.target || null,
    targetName: pact.target ? company(S, pact.target) : null,
    method: pact.method || null,
    methodName: pact.method ? dipText(pact.method) : null,
  } : null;

  if (targetId === 'player') {
    const guards = [];
    if (d) {
      for (const origin of members) for (const role of roles) {
        const person = origin + '.' + role;
        if (origin === 'player' && !chief(S, role)) continue;
        if (owner(S, person) !== 'player') continue;
        const guardedUntil = d.guards[person] ?? 0;
        const guarded = guardedUntil > S.t;
        const trainId = 'dip/train/' + person;
        const equityId = 'dip/equity/' + person;
        guards.push({
          person,
          name: personName(S, person),
          guardedUntil: guarded ? guardedUntil - 1 : null,
          trainId,
          trainCost: rule('trainingCost'),
          trainWhy: guarded ? 'guarded' : globalBlock || (funds < rule('trainingCost') ? 'noCash' : null),
          equityId,
          equityPct: rule('equityCost'),
          equityWhy: guarded ? 'guarded' : globalBlock || (S.equity < rule('equityCost') ? 'noEquity' : null),
        });
      }
    }
    return {
      isPlayer: true,
      id: 'player',
      name: company(S, 'player'),
      globalBlock,
      dipStart: rule('dipStart'),
      pact: pactInfo,
      talentRes: talentBonus(S, 'player', 'res'),
      talentBiz: talentBonus(S, 'player', 'biz'),
      leaveId: pact ? 'dip/leave/' + pact.members[0] : null,
      leaveWhy: pact ? globalBlock : 'noPact',
      leaveBetrays: !!(pact && pact.target),
      tradeId: pact?.target ? 'dip/trade/' + pact.target : null,
      tradeWhy: pact?.target ? globalBlock : 'noBlockade',
      guards,
    };
  }

  const b = targetId;
  const r = rivalOf(S, b);
  if (!r) return null;
  const e = edge(S, 'player', b);
  const trVal = trust(e);
  const isHostile = d ? hostile(S, 'player', b) : e.rel <= rule('hostileRel');
  const isAllied = d ? allied(S, 'player', b) : false;
  const status = isHostile ? 'hostile' : isAllied ? 'allied' : 'neutral';
  const other = d ? pactOf(S, b) : null;
  const consentsToPlayer = d ? accepts(S, b, 'player') : false;
  const playerConsents = d ? accepts(S, 'player', b) : false;
  const opinionCode = isHostile ? 'hostile' : isAllied ? 'allied' : (e.signed && trVal < rule('allyTrust')) ? 'brokenTrust' : consentsToPlayer ? 'open' : 'guarded';
  const invited = !!(d?.invites?.[b]?.until > S.t);

  // Alliance / Pact action
  let pactAction = null;
  if (invited && !pact && !other) {
    const why = globalBlock || (!consentsToPlayer ? 'noConsent' : null);
    pactAction = { kind: 'accept', id: 'dip/accept/' + b, cost: 0, why };
  } else if (pact && pact.members.includes(b)) {
    pactAction = { kind: 'leave', id: 'dip/leave/' + pact.members[0], cost: 0, why: globalBlock, betrays: !!pact.target };
  } else if (pact && !other && pact.target !== b && !pact.approved?.includes(b)) {
    const why = pact.members.length >= rule('pactMax') ? 'pactFull'
      : !pact.members.every(m => accepts(S, m, b)) ? 'alliesDisapprove' : globalBlock;
    pactAction = { kind: 'approve', id: 'dip/approve/' + b, cost: 0, why };
  } else if (!pact && other) {
    let why = null;
    if (other.members[0] !== b) why = 'notLeader';
    else if (other.target === 'player') why = 'blockadingYou';
    else if (other.members.length >= rule('pactMax')) why = 'pactFull';
    else if (other.members.includes('player') && !other.approved?.includes('player')) why = 'notApproved';
    else if (!other.members.every(m => accepts(S, m, 'player') && accepts(S, 'player', m))) why = isHostile ? 'hostile' : 'noConsent';
    else why = globalBlock;
    pactAction = { kind: 'join', id: 'dip/join/' + b, cost: 0, why, leaderName: company(S, other.members[0]) };
  } else {
    const dur = clamp(Math.round(Number(duration) || rule('pactTerm')), rule('pactShort'), rule('pactLong'));
    const chosenTerm = book.TREATIES[term] ? term : 'compact';
    let why = null;
    if (pact) why = 'alreadyInPact';
    else if (other) why = 'targetInPact';
    else if (isHostile || hostile(S, b, 'player')) why = 'hostile';
    else if (!consentsToPlayer) why = (e.signed && trVal < rule('allyTrust')) ? 'brokenTrust' : 'noConsent';
    else if (!playerConsents) why = 'playerLowOpinion';
    else why = globalBlock;
    pactAction = { kind: 'ally', id: `dip/ally/${b}/${chosenTerm}/${dur}`, cost: 0, why, term: chosenTerm, duration: dur };
  }

  // Blockade or Secret Trade action
  let blockAction;
  if (pact?.target === b) {
    blockAction = { kind: 'trade', id: 'dip/trade/' + b, cost: 0, why: globalBlock };
  } else {
    const method = ['gpu', 'eco', 'press'].includes(blockMethod) ? blockMethod : 'gpu';
    let why = null;
    if (!pact) why = 'needAlly';
    else if (pact.members.includes(b)) why = 'isAlly';
    else if (!clauses(pact.term).includes('embargo')) why = 'noEmbargoClause';
    else if (pact.target) why = 'alreadyBlockading';
    else if (!pact.members.every(m => m === 'player' || allied(S, m, 'player'))) why = 'allyTrustLow';
    else if (clauses(pact.term).includes('vote') && votes(S, pact, 'player', b).length <= pact.members.length / 2) why = 'insufficientVotes';
    else if (globalBlock) why = globalBlock;
    else if (funds < rule('monthlyFee')) why = 'noCash';
    blockAction = { kind: 'block', id: `dip/block/${b}/${method}`, cost: rule('monthlyFee'), why, method };
  }

  // Negotiate relief & Report monopoly (counter-blockade)
  const blockadingUs = other?.target === 'player';
  let negotiateWhy = null;
  if (isHostile || (d && hostile(S, b, 'player'))) negotiateWhy = 'hostile';
  else if (!blockadingUs) negotiateWhy = 'notBlockading';
  else if (b !== other.members[0]) negotiateWhy = 'notLeader';
  else if (!consentsToPlayer) negotiateWhy = 'noConsent';
  else if (globalBlock) negotiateWhy = globalBlock;
  else if (funds < rule('monthlyFee')) negotiateWhy = 'noCash';
  const negotiateAction = { kind: 'negotiate', id: 'dip/negotiate/' + b, cost: rule('monthlyFee'), why: negotiateWhy };

  let reportWhy = null;
  if (!blockadingUs) reportWhy = 'notBlockading';
  else if (b !== other.members[0]) reportWhy = 'notLeader';
  else if (globalBlock) reportWhy = globalBlock;
  const reportAction = { kind: 'report', id: 'dip/report/' + b, cost: 0, why: reportWhy };

  const bribeAction = blockadingUs ? {
    kind: 'bribe',
    id: 'dip/bribe/' + b,
    cost: rule('defectionPrice'),
    why: globalBlock || (funds < rule('defectionPrice') ? 'noCash' : null),
  } : null;

  // Poaching & active bids for people owned by b (or bids involving b)
  const poachActions = [];
  if (d) {
    for (const origin of members) for (const role of roles) {
      const person = origin + '.' + role;
      if (origin === 'player' && b === 'player') continue;
      if (owner(S, person) !== b) continue;
      const bid = d.bids.find(x => x.person === person);
      if (bid) {
        const amount = bid.price + rule('bidStep');
        const isCounter = bid.from !== 'player';
        let why = null;
        if (bid.next !== 'player') why = 'waitRival';
        else if (bid.at >= S.t) why = 'waitNextMonth';
        else if (bid.round >= rule('bidRounds')) why = 'maxRounds';
        else if (globalBlock) why = globalBlock;
        else if (funds < amount) why = 'noCash';
        poachActions.push({
          kind: isCounter ? 'counter' : 'raise',
          person,
          personName: personName(S, person),
          id: `dip/${isCounter ? 'counter' : 'raise'}/${person}/${amount}`,
          cost: amount,
          round: bid.round,
          maxRounds: rule('bidRounds'),
          why,
        });
      } else {
        const price = rule('openingBid') + ((d.guards[person] ?? 0) > S.t ? rule('guardPremium') : 0);
        const why = globalBlock || (funds < price ? 'noCash' : null);
        poachActions.push({
          kind: 'poach',
          person,
          personName: personName(S, person),
          id: `dip/poach/${b}/${person}`,
          cost: price,
          willBetray: allied(S, 'player', b),
          why,
        });
      }
    }
  }

  const rank = 1 + S.rivals.filter(x => x.bench > r.bench).length + (S.model && S.model.bench > r.bench ? 1 : 0);
  const style = RIVALS.find(row => row.id === b)?.style ?? '';
  return {
    isPlayer: false,
    id: b,
    name: company(S, b),
    boss: rivalName(r, 'boss'),
    style,
    rank,
    bench: r.bench,
    rel: e.rel,
    trust: trVal,
    status,
    opinionCode,
    invited,
    blockaded: pactBlockedTarget(S, b),
    otherPact: other ? {
      leader: other.members[0],
      leaderName: company(S, other.members[0]),
      members: other.members.map(m => company(S, m)),
      clausesText: termsName(other.term),
      until: other.until - 1,
      target: other.target || null,
      targetName: other.target ? company(S, other.target) : null,
      methodName: other.method ? dipText(other.method) : null,
    } : null,
    globalBlock,
    dipStart: rule('dipStart'),
    pactAction,
    blockAction,
    negotiateAction,
    reportAction,
    bribeAction,
    poachActions,
  };
}

export function diplomacyBottomData(S) {
  const d = S.diplomacy;
  if (!d) return { pacts: [], blockades: [], bids: [], people: [] };
  const activePacts = d.pacts.filter(p => p.until > S.t);
  const pacts = activePacts.map(p => ({
    members: p.members.map(m => company(S, m)),
    clausesText: termsName(p.term),
    votes: p.votes ? p.votes.length : null,
    voters: p.voters ?? null,
    targetName: p.target ? company(S, p.target) : null,
    methodName: p.method ? dipText(p.method) : null,
    until: p.until - 1,
  }));
  const blockades = activePacts.filter(p => !!p.target).map(p => {
    const activeMembers = participating(S, p);
    const list = activeMembers.length >= rule('pactMin') ? activeMembers : p.members;
    return {
      initiators: list.map(m => company(S, m)),
      targetName: company(S, p.target),
      method: p.method,
      methodName: dipText(p.method),
      power: blockPower(S, list),
      monthlyCost: rule('monthlyFee'),
      active: activeMembers.length >= rule('pactMin'),
    };
  });
  const funds = money(S, 'player');
  const bids = d.bids.map(b => {
    const amount = b.price + rule('bidStep');
    const canRespond = !S.over && S.t >= rule('dipStart') && d.playerMonth !== S.t && b.next === 'player' && b.at < S.t && b.round < rule('bidRounds') && funds >= amount;
    const isCounter = b.from !== 'player';
    return {
      person: b.person,
      personName: personName(S, b.person),
      fromName: company(S, b.from),
      toName: company(S, b.to),
      highName: company(S, b.high),
      nextName: company(S, b.next),
      round: b.round,
      maxRounds: rule('bidRounds'),
      price: b.price,
      nextAmount: amount,
      canRespond,
      isCounter,
      actionId: `dip/${isCounter ? 'counter' : 'raise'}/${b.person}/${amount}`,
    };
  });
  const people = Object.entries(d.people).map(([person, ownerId]) => ({
    personName: personName(S, person),
    ownerName: company(S, ownerId),
  }));
  return { pacts, blockades, bids, people };
}

export function diplomacyLines(S) {
  const all=ids(S), lines=S.diplomacy.pacts.filter(p=>p.until>S.t).map(p=>dipText('pact',{成员:p.members.map(m=>company(S,m)).join(' / '),条款:termsName(p.term)+(p.votes?' · '+dipText('ballot',{同意:p.votes.length,总数:p.voters}):'')+(p.target?' · '+describe(S,'dip/block/'+p.target+'/'+p.method):''),月份:p.until-1}));
  for (const b of S.diplomacy.bids) lines.push(dipText('pendingBid',{人选:personName(S,b.person),回合:b.round,金额:b.price,公司:company(S,b.high)}));
  for (const [person,id] of Object.entries(S.diplomacy.people)) lines.push(dipText('staffLine',{人选:personName(S,person),公司:company(S,id)}));
  for (const [i,a] of all.entries()) for (const b of all.slice(i+1)) {
    const e=edge(S,a,b);
    lines.push(dipText('relation',{公司:company(S,a),对象:company(S,b),状态:dipText(hostile(S,a,b)?'hostile':allied(S,a,b)?'allied':'neutral'),好感:e.rel,信任:trust(e)}));
  }
  return lines;
}
