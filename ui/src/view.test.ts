import React, { createElement, type ReactElement } from 'react';
import { renderToString } from 'react-dom/server';
import { expect, test } from 'vitest';

// ---- components without a browser: what they draw and what their handlers do
const g = globalThis as any;
g.window = { setTimeout, chrome: { webview: { addEventListener: () => {}, postMessage: () => {} } } };
g.document = { getElementById: () => null };
g.localStorage = { getItem: () => null, setItem: () => {}, removeItem: () => {} };
const { useStore } = await import('./store'), { Num } = await import('./ui'), { Steps } = await import('./Steps');
React.useSyncExternalStore = (_, get) => get(); // the server renderer would only see the state at the start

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
test('a folded block counts its actions in the right number', () => {
  const step = (id: string, children?: object[]) => ({ id, action: children ? 'if' : 'x', params: {}, children });
  const drawn = (language: 'de' | 'en', n: number) => {
    useStore.setState(s => ({ settings: { ...s.settings, language }, closed: new Set(['i']), defs: { if: { shape: 'if', name: { de: 'Wenn', en: 'If' }, params: [], outputs: [] } as any }, doc: { flow: { name: 'A', variables: [], subflows: [{ name: 'Main', steps: [step('i', Array.from({ length: n }, (_, k) => step('k' + k)))] }] }, elements: [] } as any }));
    return renderToString(createElement(Steps));
  };
  expect(drawn('de', 1)).toContain('>1 Aktion<'); expect(drawn('de', 2)).toContain('>2 Aktionen<');
  expect(drawn('en', 1)).toContain('>1 action<'); expect(drawn('en', 2)).toContain('>2 actions<');
});
