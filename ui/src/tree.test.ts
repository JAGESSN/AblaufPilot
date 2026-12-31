import { describe, expect, it } from 'vitest';
import { search } from './search';
import { all, copyOf, find, insert, move, placeFor, remove, rows, span, update, withBranches } from './tree';
import type { ActionDef, Shape, Step } from './types';

const s = (id: string, action = 'x', children?: Step[]): Step => ({ id, action, params: {}, ...(children && { children }) });
const shape = (a: string) => (['if', 'else', 'elseIf', 'loop', 'switch', 'case'].includes(a) ? a : a ? 'step' : undefined) as Shape | undefined;
const ids = (l: Step[]): string => l.map(x => x.id + (x.children ? '(' + ids(x.children) + ')' : '')).join(' ');
const T = [s('a'), s('i', 'if', [s('b'), s('c')]), s('e', 'else', [s('d')]), s('f')];
const set = (...x: string[]) => new Set(x);
const def = (shape: Shape) => ({ shape }) as ActionDef;

describe('tree', () => {
  it('keeps the identity of untouched steps', () => {
    const r = update(T, 'c', x => ({ ...x, disabled: true }));
    expect(r[0]).toBe(T[0]); expect(r[2]).toBe(T[2]); expect(find(r, 'c')!.step.disabled).toBe(true);
    expect(update(T, 'none', x => x)).toBe(T);
    expect(remove(T, set('none'))[0]).toBe(T);
  });
  it('moves within a list, into blocks and out of them', () => {
    expect(ids(move(T, set('a'), { parent: null, index: 4 }))).toBe('i(b c) e(d) f a');
    expect(ids(move(T, set('a', 'f'), { parent: 'i', index: 1 }))).toBe('i(b a f c) e(d)');
    expect(ids(move(T, set('b', 'd'), { parent: null, index: 0 }))).toBe('b d a i(c) e() f');
    expect(ids(move(T, set('b'), { parent: 'i', index: 0 }))).toBe(ids(T));
  });
  it('never moves a block into itself', () => {
    expect(move(T, set('i'), { parent: 'i', index: 0 })).toBe(T);
    const deep = [s('l', 'loop', [s('i', 'if', [s('b')])])];
    expect(move(deep, set('l'), { parent: 'i', index: 0 })).toBe(deep);
  });
  it('takes the branches of an If along', () => {
    expect([...withBranches(T, set('i'), shape)]).toEqual(['i', 'e']);
    expect([...withBranches(T, set('a'), shape)]).toEqual(['a']);
    expect([...withBranches(T, set('e'), shape)]).toEqual(['e']);
  });
  it('gives copies new ids at every level', () => {
    const c = copyOf(T[1]);
    expect(new Set([...all([c]), ...all([T[1]])].map(x => x.id)).size).toBe(6);
  });
  it('lists rows with ends, empty blocks and stable numbers when collapsed', () => {
    const r = rows([...T, s('l', 'loop'), s('z')], shape, set());
    expect(r.map(x => x.kind[0] + x.step.id).join(' ')).toBe('sa si sb sc ei se sd ee sf sl el el sz');
    expect(r.filter(x => x.kind === 'end').map(x => x.last)).toEqual([false, true, true]);
    expect(rows(T, shape, set('i')).filter(x => x.kind === 'step').map(x => x.line)).toEqual([1, 2, 5, 6, 7]);
  });
  it('finds a sensible place for new steps', () => {
    expect(placeFor(T, undefined, def('step'), shape)).toEqual({ parent: null, index: 4 });
    expect(placeFor(T, 'a', def('step'), shape)).toEqual({ parent: null, index: 1 });
    expect(placeFor(T, 'i', def('step'), shape)).toEqual({ parent: 'i', index: 0 });
    expect(placeFor(T, 'i', def('elseIf'), shape)).toEqual({ parent: null, index: 2 });
    expect(placeFor([s('w', 'switch', [s('k', 'case')])], 'w', def('case'), shape)).toEqual({ parent: 'w', index: 1 });
    expect(placeFor([s('w', 'switch', [s('k', 'case')])], 'k', def('case'), shape)).toEqual({ parent: 'w', index: 1 });
    expect(ids(insert(T, { parent: 'e', index: 1 }, [s('n')]))).toBe('a i(b c) e(d n) f');
  });
});

it('search ranks titles first, ignores accents and needs every word', () => {
  const L = [['Datei löschen', 'files remove'], ['Ordner löschen', 'folder'], ['Text zuschneiden', 'losch'], ['Datei lesen', '']];
  const q = (x: string) => search(x, L, i => i[0], i => i[1]).map(i => i[0]);
  expect(q('losch')).toEqual(['Datei löschen', 'Ordner löschen', 'Text zuschneiden']);
  expect(q('datei lösch')).toEqual(['Datei löschen']);
  expect(q('remove')).toEqual(['Datei löschen']);
  expect(q('quatsch')).toEqual([]);
  expect(q('')).toHaveLength(4);
});

it('selects everything between the fixed end and the target', () => {
  const l = ['a', 'b', 'c', 'd'];
  expect(span(l, 'b', 'd')).toEqual(['b', 'c', 'd']); expect(span(l, 'c', 'a')).toEqual(['c', 'b', 'a']);
  expect(span(l, 'b', 'b')).toEqual(['b']); expect(span(l, 'hidden', 'b')).toEqual(['b']);
});

it('dropping something where it already is changes nothing', () => {
  expect(move(T, set('b'), { parent: 'i', index: 0 })).toBe(T); expect(move(T, set('b'), { parent: 'i', index: 1 })).toBe(T);
  expect(move(T, set('b'), { parent: 'i', index: 2 })).not.toBe(T);
});
