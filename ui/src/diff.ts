import type { Step } from './types';

/** One line of a comparison. "gone" lines stand where the step used to be, and so do the steps lost inside it. */
export interface Line { step: Step; depth: number; is: 'same' | 'new' | 'changed' | 'moved' | 'gone'; before?: Step }
type Place = { step: Step; parent: string | null };

const walk = (l: Step[], parent: string | null, to: Map<string, Place>) => { for (const step of l) { to.set(step.id, { step, parent }); walk(step.children ?? [], step.id, to); } return to; };
const text = (s: Step) => JSON.stringify([s.action, Object.entries(s.params).sort(), Object.entries(s.outputs ?? {}).sort(), !!s.disabled, s.onError ?? null]);
/** Which ids kept their order: the longest run both lists share. The others have moved. */
function kept(a: string[], b: string[]) {
  const n = a.map(() => 0), via = a.map(() => -1), at = a.map(x => b.indexOf(x));
  let best = -1;
  for (let i = 0; i < a.length; i++) {
    for (let j = 0; j < i; j++) if (at[j] < at[i] && n[j] > n[i] - 1 && n[j] + 1 > n[i]) { n[i] = n[j] + 1; via[i] = j; }
    if (best < 0 || n[i] > n[best]) best = i;
  }
  const r = new Set<string>();
  for (let i = best; i >= 0; i = via[i]) r.add(a[i]);
  return r;
}

export function compare(before: Step[], after: Step[]): Line[] {
  const was = walk(before, null, new Map()), now = walk(after, null, new Map()), out: Line[] = [];
  const go = (old: Step[], l: Step[], parent: string | null, depth: number) => {
    const still = l.filter(s => was.get(s.id)?.parent === parent && was.has(s.id)).map(s => s.id), calm = kept(old.filter(s => still.includes(s.id)).map(s => s.id), still);
    let next = 0;
    const drop = (s: Step, d: number) => { if (!now.has(s.id)) out.push({ step: s, depth: d, is: 'gone' }); s.children?.forEach(c => drop(c, d + 1)); };
    const gone = (until: number) => { for (; next < until; next++) if (!now.has(old[next].id)) drop(old[next], depth); };
    for (const step of l) {
      const w = was.get(step.id);
      // What was taken out in front of this step comes first.
      if (calm.has(step.id)) gone(old.findIndex(s => s.id === step.id));
      // Inside something new the new frame already says it.
      const is = !w ? 'new' : text(w.step) !== text(step) ? 'changed' : calm.has(step.id) || (w.parent !== parent && parent !== null && !was.has(parent)) || (w.parent !== null && !now.has(w.parent)) ? 'same' : 'moved';
      out.push({ step, depth, is, ...(w && { before: w.step }) });
      go(w?.step.children ?? [], step.children ?? [], step.id, depth + 1);
    }
    gone(old.length);
  };
  go(before, after, null, 0);
  return out;
}

/** Only what changed, with a neighbour on both sides for orientation. A number stands for that many lines left out. */
export function short(l: Line[]): (Line | number)[] {
  const near = l.map((_, i) => [i - 1, i, i + 1].some(j => l[j] && l[j].is !== 'same')), r: (Line | number)[] = [];
  l.forEach((x, i) => {
    // The frame around a change always stays, otherwise the change hangs in the air.
    const frame = () => { for (let j = i + 1; j < l.length && l[j].depth > x.depth; j++) if (l[j].is !== 'same') return true; return false; };
    if (near[i] || frame()) r.push(x); else if (typeof r.at(-1) === 'number') r[r.length - 1] = (r.at(-1) as number) + 1; else r.push(1);
  });
  return r;
}

/** The values that differ, old and new. */
export const values = (a: Step, b: Step) => [...new Set([...Object.keys(a.params), ...Object.keys(b.params)])].filter(k => (a.params[k] ?? '') !== (b.params[k] ?? '')).map(name => ({ name, from: a.params[name], to: b.params[name] }));
