import { beforeEach, expect, test, vi } from 'vitest';
import type { Step, UiElement } from './types';

// ---- a host that answers from memory, as in store.test.ts
let tell: (e: { data: any }) => void, sent: [string, any][] = [], fail: Record<string, string> = {}, wait: Record<string, Promise<unknown>> = {}, files: Record<string, any> = {}, say: Record<string, unknown> = {};
const g = globalThis as any;
const answer = (m: string, a: any): unknown => ({
  'flow.load': () => structuredClone(files[a.name]), 'flow.save': () => { files[a.flow.name] = structuredClone(a); return []; },
  'flow.rename': () => { files[a.to] = files[a.name]; files[a.to].flow.name = a.to; delete files[a.name]; return []; },
}[m] ?? (() => say[m] ?? []))();
g.window = { setTimeout: (f: () => void, ms: number) => setTimeout(f, ms), chrome: { webview: {
  addEventListener: (_: string, f: typeof tell) => { tell = f; },
  postMessage: async ({ id, method, args }: any) => { sent.push([method, args]); await wait[method]; tell({ data: fail[method] ? { id, error: fail[method] } : { id, result: answer(method, args) } }); },
} } };
g.requestAnimationFrame = (f: () => void) => setTimeout(f, 0);
g.document = { getElementById: () => null };
g.localStorage = { getItem: () => null, setItem: () => {}, removeItem: () => {} };
const S = await import('./store'), get = S.useStore.getState, set = S.useStore.setState;

const s = (id: string, action = 'x', params: Record<string, string> = {}, children?: Step[]): Step => ({ id, action, params, ...(children && { children }) });
const file = (name: string, steps: Step[], elements: UiElement[] = []) => { files[name] = { flow: { name, variables: [], subflows: [{ name: 'Main', steps }] }, elements }; };
const main = () => get().doc!.flow.subflows[0].steps, ids = (l = main()): string => l.map(x => x.id + (x.children?.length ? '(' + ids(x.children) + ')' : '')).join(' ');
const event = (name: string, data: object) => tell({ data: { event: name, data } });
const def = (shape: string, params: object[] = []) => ({ shape, params, outputs: [] }) as any;
const defs = { x: { ...def('step', [{ name: 'el', type: 'element' }]), id: 'x' }, if: def('if'), else: def('else'), sw: def('switch'), cs: def('case') };

beforeEach(async () => {
  vi.useRealTimers(); event('flow.removed', { name: get().doc?.flow.name ?? '' }); sent = []; fail = {}; wait = {}; files = {}; say = {};
  set({ doc: null, run: null, result: null, log: [], vars: {}, times: {}, breaks: new Set(), toasts: [], saving: false, sel: [], sub: 'Main', view: 'flows', closed: new Set(), flows: [], defs });
});

const start = (run: object | null) => { say = { init: { version: '1', groups: [], actions: Object.entries(defs).map(([id, d]) => ({ ...d, id })), settings: get().settings, flows: [], functions: [], home: { stuck: false }, run } }; return S.init(); };
test('a run that began before the page is shown and stays out of the open flow', async () => {
  file('A', [s('a')]); file('B', [s('b')]);
  await start({ flow: 'A', at: '08:00:00.000' }); expect(get().run).toEqual({ flow: 'A', state: 'running' });
  await S.openFlow('A'); expect(get().log).toMatchObject([{ text: 'Gestartet', at: '08:00:00.000' }]);
  await S.openFlow('B'); event('steps', { events: [{ kind: 'log', text: 'von A' }, { kind: 'stepDone', step: 'b', ms: 5 }], vars: { X: 1 } });
  expect(get()).toMatchObject({ log: [], vars: {}, times: {} });
  event('run', { state: 'finished', flow: 'A', ok: true, ms: 1, at: '' }); expect(get()).toMatchObject({ run: null, result: null });
});
test('events of an unknown run never go into the open flow', async () => {
  file('A', [s('a')]); await start(null); expect(get().run).toBe(null); await S.openFlow('A');
  event('steps', { events: [{ kind: 'log', text: 'fremd' }, { kind: 'stepDone', step: 'a', ms: 5 }], vars: { X: 1 } });
  event('run', { state: 'finished', flow: 'A', ok: false, error: 'kaputt', errorStep: 'a', ms: 1, at: '' });
  expect(get()).toMatchObject({ log: [], vars: {}, times: {}, result: null, sel: [] }); expect(get().toasts.at(-1)!.text).toContain('kaputt');
});
