import { expect, test } from 'vitest';
import { compare, short, values } from './diff';
import type { Step } from './types';

const s = (id: string, params: Record<string, string> = {}, children?: Step[]): Step => ({ id, action: 'x', params, ...(children && { children }) });
const say = (a: Step[], b: Step[]) => compare(a, b).map(l => '>'.repeat(l.depth) + l.step.id + (l.is === 'same' ? '' : ':' + l.is)).join(' ');

test('new, changed, removed and moved steps are told apart', () => {
  const a = [s('a'), s('b', { t: '1' }), s('c')];
  expect(say(a, a)).toBe('a b c');
  expect(say(a, [s('a'), s('n'), s('b', { t: '2' }), s('c')])).toBe('a n:new b:changed c');
  expect(say(a, [s('a'), s('c')])).toBe('a b:gone c');
  expect(say(a, [s('c')])).toBe('a:gone b:gone c');
  expect(say(a, [s('c'), s('a'), s('b', { t: '1' })])).toBe('c:moved a b');
  expect(say(a, [])).toBe('a:gone b:gone c:gone');
  expect(say([], [s('n')])).toBe('n:new');
});
test('what goes into a new loop is not moved, what leaves a removed one neither', () => {
  expect(say([s('a'), s('b'), s('c')], [s('l', {}, [s('a'), s('b')]), s('c')])).toBe('l:new >a >b c');
  expect(say([s('l', {}, [s('a'), s('b')]), s('c')], [s('a'), s('b'), s('c')])).toBe('a b l:gone c');
  expect(say([s('l', {}, [s('a')]), s('c')], [s('l', {}, [s('a'), s('c')])])).toBe('l >a >c:moved');
  // Everything that goes with a removed block is named, what stays is not.
  expect(say([s('l', {}, [s('a'), s('b')]), s('c')], [s('c')])).toBe('l:gone >a:gone >b:gone c');
  expect(say([s('l', {}, [s('a'), s('b')])], [s('a')])).toBe('a l:gone >b:gone');
});
test('disabled, error handling and results count as a change, the order of values does not', () => {
  expect(say([s('a', { x: '1', y: '2' })], [s('a', { y: '2', x: '1' })])).toBe('a');
  expect(say([s('a')], [{ ...s('a'), disabled: true }])).toBe('a:changed');
  expect(say([s('a')], [{ ...s('a'), outputs: { R: 'Mine' } }])).toBe('a:changed');
  expect(values(s('a', { x: '1', y: '2' }), s('a', { x: '3', z: '4' }))).toEqual([{ name: 'x', from: '1', to: '3' }, { name: 'y', from: '2', to: undefined }, { name: 'z', from: undefined, to: '4' }]);
});
test('long unchanged parts are left out, the frame around a change is not', () => {
  const many = Array.from({ length: 8 }, (_, i) => s('s' + i)), look = (a: Step[], b: Step[]) => short(compare(a, b)).map(x => (typeof x === 'number' ? x : x.step.id)).join(' ');
  expect(look(many, many.map(x => (x.id === 's4' ? s('s4', { t: '1' }) : x)))).toBe('3 s3 s4 s5 2');
  const box = (last: Step) => [s('l', {}, [...many, last])];
  expect(look(box(s('z')), box(s('z', { t: '1' })))).toBe('l 7 s7 z');
});
