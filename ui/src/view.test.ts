import { createElement, type ReactElement } from 'react';
import { renderToString } from 'react-dom/server';
import { expect, test } from 'vitest';

// ---- components without a browser: what they draw and what their handlers do
const g = globalThis as any;
g.window = { setTimeout, chrome: { webview: { addEventListener: () => {}, postMessage: () => {} } } };
g.document = { getElementById: () => null };
g.localStorage = { getItem: () => null, setItem: () => {}, removeItem: () => {} };
const { Num } = await import('./ui');

/** What the field hands over when this is typed. */
function typed(text: string, props: Partial<Parameters<typeof Num>[0]> = {}) {
  const got: number[] = []; let el!: ReactElement<any>;
  renderToString(createElement(() => { el = Num({ value: 0, set: v => got.push(v), ...props }); return null; }));
  el.props.onChange({ target: { value: text, validity: { badInput: false } } });
  return got;
}
test('a field for whole numbers never hands over a fraction', () => {
  for (const [text, is] of [['2.5', 3], ['2.4', 2], ['1e-3', 0], ['7', 7], ['', 0], ['-5', 0], ['99.9', 100], ['3000000000', 100]] as const) expect(typed(text, { max: 100 })).toEqual([is]);
  expect(typed('1.5', { max: 10000, step: 50 })).toEqual([2]);
  expect(typed('1.5', { step: 0.5 })).toEqual([1.5]); expect(typed('0.25', { step: 0.5 })).toEqual([0.25]);
});
