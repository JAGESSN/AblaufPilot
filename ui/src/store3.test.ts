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

function file(name: string, steps: Step[]) { files[name] = { flow: { format: 1, name, description: '', variables: [], subflows: [{ name: 'Main', steps }] }, elements: [] }; }
const calls = (m: string) => sent.filter(x => x[0] === m).length, told = () => get().toasts.map(x => x.text), later = (ms: number) => new Promise(r => setTimeout(r, ms));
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
