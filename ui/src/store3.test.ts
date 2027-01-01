import { beforeEach, expect, test } from 'vitest';
import type { Step } from './types';

// ---- a host that answers from memory, as in store.test.ts
let tell: (e: { data: any }) => void, sent: [string, any][] = [], wait: Record<string, Promise<unknown>> = {}, files: Record<string, any> = {}, say: Record<string, unknown> = {};
const g = globalThis as any, listed = () => Object.keys(files).map(name => ({ name, description: '', steps: 0, modified: '' }));
const answer = (m: string, a: any): unknown => {
  if (m === 'flow.create') { if (files[a.name]) throw new Error('gibt es schon'); file(a.name, []); return listed(); }
  if (m === 'flow.load') return structuredClone(files[a.name]);
  if (m === 'flow.save') { files[a.flow.name] = structuredClone(a); return []; }
  return m === 'flows' ? listed() : say[m] ?? [];
};
g.window = { setTimeout: (f: () => void, ms: number) => setTimeout(f, ms), chrome: { webview: {
  addEventListener: (_: string, f: typeof tell) => { tell = f; },
  postMessage: async ({ id, method, args }: any) => { sent.push([method, args]); await wait[method]; let data; try { data = { id, result: answer(method, args) }; } catch (e) { data = { id, error: (e as Error).message }; } tell({ data }); },
} } };
g.requestAnimationFrame = (f: () => void) => setTimeout(f, 0);
g.document = { getElementById: () => null };
g.localStorage = { getItem: () => null, setItem: () => {}, removeItem: () => {} };
const S = await import('./store'), get = S.useStore.getState, set = S.useStore.setState;

const s = (id: string, action = 'x', params: Record<string, string> = {}): Step => ({ id, action, params });
function file(name: string, steps: Step[]) { files[name] = { flow: { format: 1, name, description: '', variables: [], subflows: [{ name: 'Main', steps }] }, elements: [] }; }
const main = () => get().doc!.flow.subflows[0].steps, calls = (m: string) => sent.filter(x => x[0] === m).length, told = () => get().toasts.map(x => x.text), later = (ms: number) => new Promise(r => setTimeout(r, ms));
const def = (shape: string, params: object[] = []) => ({ shape, params, outputs: [] }) as any;

beforeEach(() => {
  sent = []; wait = {}; files = {}; say = {};
  set({ doc: null, run: null, result: null, toasts: [], saving: false, sel: [], sub: 'Main', view: 'flows', flows: [], side: 'step', defs: { x: def('step'), if: def('if'), list: def('step', [{ name: 'list', type: 'variable' }]) } });
});

test('a second click while the first one is still at work changes nothing', async () => {
  let go = () => {}; wait['flow.create'] = new Promise<void>(r => { go = r; });
  const both = [S.createFlow(), S.createFlow()]; await later(1); go(); await Promise.all(both);
  expect(Object.keys(files)).toEqual(['Neuer Flow']); expect(get().doc?.flow.name).toBe('Neuer Flow'); expect(told()).toEqual([]);
  await S.createFlow(); expect(Object.keys(files)).toEqual(['Neuer Flow', 'Neuer Flow 2']);
  wait['run.start'] = later(20); await Promise.all([S.playPause(), S.playPause(), S.stepOnce(), S.start({}, 'Neuer Flow')]); expect(calls('run.start')).toBe(1);
  await S.start(); expect(calls('run.start')).toBe(2);
});

test('steps written by hand that no flow can hold are refused with a reason', async () => {
  file('A', [s('a')]); await S.openFlow('A'); const put = (...steps: unknown[]) => { set({ toasts: [] }); return S.paste(JSON.stringify({ ablaufpilot: 1, steps })); };
  const bad: [object, string][] = [[{ outputs: 'x' }, 'outputs'], [{ outputs: { value: 5 } }, 'outputs'], [{ onError: 'x' }, 'onError'], [{ onError: { mode: 'stop', retries: 'viele' } }, 'onError'], [{ onError: { mode: 'stop', retries: 1.5 } }, 'onError'], [{ onError: { mode: 'weiter' } }, 'onError'],
    [{ disabled: 'ja' }, 'disabled'], [{ params: 'x' }, 'params'], [{ params: { a: { b: 1 } } }, 'params'], [{ children: [{ action: 'x' }] }, 'children'], [{ children: 'x' }, 'children']];
  for (const [x, field] of bad) { expect(put({ action: 'x', ...x })).toBe(true); expect(main()).toHaveLength(1); expect(told()).toHaveLength(1); expect(told()[0]).toContain(field); }
  put({ action: 'if', children: [{ action: 'x', disabled: 1 }] }); expect(main()).toHaveLength(1); expect(told()[0]).toContain('disabled');
  // What is only missing is added, and plain numbers become text.
  expect(put({ action: 'if', params: { left: 1, right: null }, outputs: null, onError: { retries: 2 }, children: [{ action: 'x', disabled: true, outputs: { a: 'b' } }] }, { action: 'fremd', children: [{ action: 'x' }] })).toBe(true); expect(told()).toEqual([]);
  expect(main()[1]).toMatchObject({ params: { left: '1', right: '' }, onError: { retries: 2, retryDelay: 2, mode: 'stop' }, children: [{ disabled: true, outputs: { a: 'b' } }] }); expect(main()).toHaveLength(3);
  expect(S.paste('Hallo')).toBe(false); expect(S.paste('{"a":1}')).toBe(false);
});

test('a variable chosen with its percent signs is the same variable', async () => {
  file('A', [s('a', 'list', { list: 'zahl' }), s('b', 'list', { list: '%Zahl%' }), s('c', 'list', { list: ' %neu% ' }), s('d', 'list', { list: '%%' })]); await S.openFlow('A');
  expect(S.variableNames(get().doc!)).toEqual(['neu', 'zahl']);
});

test('what is changed while a flow is being left is saved as well', async () => {
  const off = (v: boolean) => S.editStep('a', x => ({ ...x, disabled: v })), saved = (n = 'A') => files[n].flow.subflows[0].steps[0].disabled;
  for (const [slow, ms] of [['flow.save', 1], ['flow.save', 600], ['flows', 1], ['flows', 600]] as const) {
    wait = {}; file('A', [s('a')]); await S.openFlow('A'); off(true); wait[slow] = later(900); const gone = S.closeFlow(); await later(ms); off(false); await gone; expect(get().doc).toBe(null); await S.flush(); expect(saved()).toBe(false);
  }
  wait = {}; file('B', [s('a')]); await S.openFlow('A'); wait['flow.load'] = later(100); const next = S.openFlow('B'); await later(20); off(true); await next; await S.flush(); expect(get().doc!.flow.name).toBe('B'); expect([saved(), saved('B')]).toEqual([true, undefined]);
  // The same flow once more: what was just changed is part of it.
  wait['flow.load'] = later(100); const again = S.openFlow('B'); await later(20); off(true); await again; expect(main()[0].disabled).toBe(true); expect(get().view).toBe('designer');
}, 20_000);

test('the key of the assistant also closes it in the designer', async () => {
  const { assistantKey } = await import('./Assistant'); file('A', [s('a')]); await S.openFlow('A'); set({ side: 'vars' });
  assistantKey(); expect(get().side).toBe('ai'); assistantKey(); expect(get().side).toBe('vars');
  set({ side: 'elements' }); set({ side: 'ai' }); assistantKey(); expect(get().side).toBe('elements');
});

test('going back in the help leaves a place at once, however often it was chosen', async () => {
  const { go, openHelp, useHelp } = await import('./Help'); say.manual = [{ id: 'a', title: 'A', part: '', sections: [] }, { id: 'b', title: 'B', part: '', sections: [] }];
  const at = () => useHelp.getState().trail.map(x => x.chapter + '#' + x.slug);
  await openHelp('a'); for (const _ of [1, 2, 3]) go('b'); expect(at()).toEqual(['a#', 'b#']);
  // Chosen again it is a new place, so the page scrolls there once more.
  const was = useHelp.getState().trail.at(-1); await openHelp('b'); expect(at()).toEqual(['a#', 'b#']); expect(useHelp.getState().trail.at(-1)).not.toBe(was);
  go('b', 'x'); go('b'); expect(at()).toEqual(['a#', 'b#', 'b#x', 'b#']);
});

test('a subflow cannot get the name the main one is shown with', async () => {
  file('A', [s('a')]); files.A.flow.subflows.push({ name: 'Hilfe', steps: [] }, { name: 'Haupt', steps: [] }); await S.openFlow('A'); const names = () => get().doc!.flow.subflows.map(x => x.name);
  for (const n of ['haupt', ' Main ', 'HAUPT']) { set({ toasts: [] }); S.renameSubflow('Hilfe', n); expect(names()).toEqual(['Main', 'Hilfe', 'Haupt']); expect(told()[0]).toMatch(/„(haupt|Main|HAUPT)“.*anderen Namen/); }
  S.renameSubflow('Haupt', 'Neu'); expect(names()).toEqual(['Main', 'Hilfe', 'Neu']);
});
