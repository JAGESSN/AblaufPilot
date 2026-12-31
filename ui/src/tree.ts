import type { ActionDef, Shape, Step } from './types';

/** A place between steps: child number `index` of `parent` (null = top level). */
export interface Loc { parent: string | null; index: number }
export interface Row { kind: 'step' | 'end' | 'empty'; step: Step; depth: number; loc: Loc; line: number; last: boolean }

const HOLDS = new Set<Shape>(['if', 'elseIf', 'else', 'loop', 'switch', 'case', 'default', 'region', 'onError']);
export const holds = (s?: Shape) => !!s && HOLDS.has(s);
export const newId = () => crypto.randomUUID().replaceAll('-', '').slice(0, 10);

export function find(steps: Step[], id: string, parent: string | null = null): { step: Step; loc: Loc; siblings: Step[] } | null {
  for (let i = 0; i < steps.length; i++) {
    if (steps[i].id === id) return { step: steps[i], loc: { parent, index: i }, siblings: steps };
    const r = steps[i].children && find(steps[i].children!, id, steps[i].id);
    if (r) return r;
  }
  return null;
}

/** Changes one step; everything untouched keeps its identity, so only that row renders again. */
export function update(steps: Step[], id: string, f: (s: Step) => Step): Step[] {
  let hit = false;
  const r = steps.map(s => {
    if (s.id === id) { hit = true; return f(s); }
    if (!s.children) return s;
    const c = update(s.children, id, f);
    if (c === s.children) return s;
    hit = true;
    return { ...s, children: c };
  });
  return hit ? r : steps;
}

/** Takes steps out, children included, and returns them in document order. */
export function remove(steps: Step[], ids: Set<string>): [rest: Step[], removed: Step[]] {
  const out: Step[] = [];
  const go = (l: Step[]): Step[] => {
    let changed = false;
    const r: Step[] = [];
    for (const s of l) {
      if (ids.has(s.id)) { out.push(s); changed = true; continue; }
      const c = s.children && go(s.children);
      if (c !== s.children) { changed = true; r.push({ ...s, children: c }); } else r.push(s);
    }
    return changed ? r : l;
  };
  return [go(steps), out];
}

export function insert(steps: Step[], loc: Loc, items: Step[]): Step[] {
  if (loc.parent === null) return steps.toSpliced(loc.index, 0, ...items);
  return update(steps, loc.parent, s => ({ ...s, children: (s.children ?? []).toSpliced(loc.index, 0, ...items) }));
}

export function contains(steps: Step[], ids: Set<string>, id: string): boolean {
  return steps.some(s => (ids.has(s.id) && (s.id === id || !!find(s.children ?? [], id))) || contains(s.children ?? [], ids, id));
}

type ShapeOf = (action: string) => Shape | undefined;
export const isBranch = (s?: Shape) => s === 'else' || s === 'elseIf';
const isCase = (s?: Shape) => s === 'case' || s === 'default';
/**
 * Nothing may stand between an If and its Else, so a place there moves behind the last branch.
 * Only cases may stand directly in a switch, so a place there moves into the case before it, or behind the switch when there is none.
 */
export function fit(steps: Step[], loc: Loc, first: Step | undefined, shape: ShapeOf): Loc {
  if (!first) return loc;
  const own = shape(first.action), box = loc.parent === null ? null : find(steps, loc.parent), l = box?.step.children ?? (loc.parent === null ? steps : []);
  if (box && shape(box.step.action) === 'switch' && !isCase(own)) {
    const c = l.slice(0, loc.index).findLast(x => isCase(shape(x.action)));
    return c ? { parent: c.id, index: c.children?.length ?? 0 } : fit(steps, { parent: box.loc.parent, index: box.loc.index + 1 }, first, shape);
  }
  if (!loc.index || isBranch(own)) return loc;
  let index = loc.index;
  while (isBranch(shape(l[index]?.action ?? ''))) index++;
  return { ...loc, index };
}

/** Inserts steps where they may stand. Cases go into the switch, what comes along with them into the case before the place or behind the switch. begin: into a case at its beginning */
export function put(steps: Step[], loc: Loc, items: Step[], shape: ShapeOf, begin = false): Step[] {
  const is = (s: Step) => isCase(shape(s.action)), cases = items.filter(is), rest = items.filter(s => !is(s));
  const add = (l: Step[]) => {
    const to = fit(steps, loc, l[0], shape), into = begin && to.parent !== null && to.parent !== loc.parent && find(steps, to.parent)?.loc.parent === loc.parent;
    return insert(steps, into ? { ...to, index: 0 } : to, l);
  };
  if (!cases.length || !rest.length) return add(items);
  const box = loc.parent === null ? null : find(steps, loc.parent), at = box && isCase(shape(box.step.action)) ? { parent: box.loc.parent, index: box.loc.index + 1 } : loc;
  // The rest never lands in front of a case in the same switch, so the place for the cases stays valid.
  return at.parent !== null && shape(find(steps, at.parent)!.step.action) === 'switch' ? insert(add(rest), at, cases) : add(items);
}

/** Returns the same list when nothing moves or the target lies inside the moved steps. */
export function move(steps: Step[], ids: Set<string>, loc: Loc, shape: ShapeOf = () => undefined): Step[] {
  if (loc.parent !== null && contains(steps, ids, loc.parent)) return steps;
  const mark: Step = { id: '~', action: '', params: {} };
  const [rest, moved] = remove(insert(steps, loc, [mark]), ids);
  const at = find(rest, '~')!.loc;
  const clean = remove(rest, new Set(['~']))[0];
  const r = put(clean, at, moved, shape), order = (l: Step[]) => JSON.stringify(l, ['id', 'children']);
  return order(r) === order(steps) ? steps : r;
}

export const copyOf = (s: Step): Step => ({ ...s, id: newId(), ...(s.children && { children: s.children.map(copyOf) }) });

/** "Else" belongs to its "If": whoever moves or deletes the If takes the branches along. */
export function withBranches(steps: Step[], ids: Set<string>, shape: (action: string) => Shape | undefined): Set<string> {
  const r = new Set(ids);
  const go = (l: Step[]) => {
    let take = false;
    for (const s of l) {
      const sh = shape(s.action);
      const branch = sh === 'elseIf' || sh === 'else';
      take = r.has(s.id) ? sh === 'if' || (take && branch) : take && branch;
      if (take) r.add(s.id);
      if (s.children) go(s.children);
    }
  };
  go(steps);
  return r;
}

/** Flat list for the screen. A block ends with its own row, so there is a place to drop behind it. */
export function rows(steps: Step[], shape: (action: string) => Shape | undefined, closed: Set<string>): Row[] {
  const r: Row[] = [];
  let line = 0;
  const go = (l: Step[], parent: string | null, depth: number) => l.forEach((step, index) => {
    const loc = { parent, index };
    r.push({ kind: 'step', step, depth, loc, line: ++line, last: false });
    if (!holds(shape(step.action))) return;
    const kids = step.children ?? [];
    if (closed.has(step.id)) { line += count(kids); return; }
    if (kids.length) go(kids, step.id, depth + 1);
    else r.push({ kind: 'empty', step, depth: depth + 1, loc: { parent: step.id, index: 0 }, line: 0, last: false });
    const next = shape(l[index + 1]?.action ?? '');
    r.push({ kind: 'end', step, depth, loc, line: 0, last: next !== 'else' && next !== 'elseIf' });
  });
  go(steps, null, 0);
  return r;
}
/** Where the line for a place is drawn: at a row, from its top (0) to its bottom (1), and how far to the right. */
export function edge(l: Row[], { parent, index }: Loc): { row: number; part: number; shift: number } {
  const next = l.findIndex(r => r.kind === 'step' && r.loc.parent === parent && r.loc.index === index);
  if (next >= 0) return { row: next, part: 0, shift: 0 };
  if (parent === null) return { row: l.length - 1, part: 1, shift: 0 };
  // An empty block has a row of its own, a collapsed one only its head.
  const row = l.findIndex(r => r.kind !== 'step' && r.step.id === parent);
  return row < 0 ? { row: l.findIndex(r => r.step.id === parent), part: 1, shift: 24 } : l[row].kind === 'empty' ? { row, part: 0.5, shift: 0 } : { row, part: 0, shift: 24 };
}
/** The rows from one to the other, starting with the first, so it stays the fixed end of the selection. */
export function span(ids: string[], from: string, to: string): string[] {
  const a = ids.indexOf(from), b = ids.indexOf(to);
  return a < 0 ? [to] : a > b ? ids.slice(b, a + 1).reverse() : ids.slice(a, b + 1);
}
export const count = (l: Step[]): number => l.reduce((n, s) => n + 1 + count(s.children ?? []), 0);
export const all = (l: Step[]): Step[] => l.flatMap(s => [s, ...all(s.children ?? [])]);

/** Where a new step goes: into an open block, otherwise behind the selected step. */
export function placeFor(steps: Step[], selected: string | undefined, add: ActionDef, shape: (action: string) => Shape | undefined): Loc {
  const f = selected ? find(steps, selected) : null;
  if (!f) return { parent: null, index: steps.length };
  const sh = shape(f.step.action);
  const branch = add.shape === 'else' || add.shape === 'elseIf';
  const more = isCase(add.shape);
  if (more && sh === 'switch') return { parent: f.step.id, index: f.step.children?.length ?? 0 };
  // Only cases may stand directly in a switch.
  if (holds(sh) && sh !== 'switch' && !(branch && (sh === 'if' || sh === 'elseIf')) && !(more && isCase(sh))) return { parent: f.step.id, index: 0 };
  let i = f.loc.index + 1;
  // Nothing may stand between an If and its Else.
  if (!branch) while (['else', 'elseIf'].includes(shape(f.siblings[i]?.action ?? '') ?? '')) i++;
  return { parent: f.loc.parent, index: i };
}

export const isActive = (p: { when?: string }, get: (n: string) => string) => {
  if (!p.when) return true;
  const i = p.when.indexOf('=');
  return p.when.slice(i + 1).split('|').includes(get(p.when.slice(0, i)));
};
