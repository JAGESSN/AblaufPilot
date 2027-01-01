import { beforeEach, expect, test, vi } from 'vitest';
import type { Step, UiElement } from './types';

// ---- a host that answers from memory
let tell: (e: { data: any }) => void, sent: [string, any][] = [], fail: Record<string, string> = {}, wait: Record<string, Promise<unknown>> = {}, files: Record<string, any> = {};
const kept = new Map<string, string>(), g = globalThis as any;
const answer = (m: string, a: any): unknown => ({
  'flow.load': () => structuredClone(files[a.name]), 'flow.save': () => { files[a.flow.name] = structuredClone(a); return []; },
  'flow.rename': () => { files[a.to] = files[a.name]; files[a.to].flow.name = a.to; delete files[a.name]; return []; },
}[m] ?? (() => []))();
g.window = { setTimeout: (f: () => void, ms: number) => setTimeout(f, ms), chrome: { webview: {
  addEventListener: (_: string, f: typeof tell) => { tell = f; },
  postMessage: async ({ id, method, args }: any) => { sent.push([method, args]); await wait[method]; tell({ data: fail[method] ? { id, error: fail[method] } : { id, result: answer(method, args) } }); },
} } };
g.requestAnimationFrame = (f: () => void) => setTimeout(f, 0);
g.document = { getElementById: () => null };
g.localStorage = { getItem: (k: string) => kept.get(k) ?? null, setItem: (k: string, v: string) => void kept.set(k, v), removeItem: (k: string) => void kept.delete(k) };
const S = await import('./store'), get = S.useStore.getState, set = S.useStore.setState;

const s = (id: string, action = 'x', params: Record<string, string> = {}, children?: Step[]): Step => ({ id, action, params, ...(children && { children }) });
const file = (name: string, steps: Step[], elements: UiElement[] = []) => { files[name] = { flow: { name, variables: [], subflows: [{ name: 'Main', steps }] }, elements }; };
export const el = (name: string, selector: string) => ({ id: name + selector, name, kind: 'web', selector }) as unknown as UiElement;
const main = () => get().doc!.flow.subflows[0].steps, ids = (l = main()): string => l.map(x => x.id + (x.children?.length ? '(' + ids(x.children) + ')' : '')).join(' ');
export const event = (name: string, data: object) => tell({ data: { event: name, data } });
const def = (shape: string, params: object[] = []) => ({ shape, params, outputs: [] }) as any;
export const IF = [s('a'), s('i', 'if', {}, [s('b')]), s('e', 'else', {}, [s('c')]), s('f')];

beforeEach(() => {
  vi.useRealTimers(); sent = []; fail = {}; wait = {}; files = {}; kept.clear();
  set({ doc: null, run: null, result: null, log: [], vars: {}, times: {}, breaks: new Set(), toasts: [], saving: false, sel: [], sub: 'Main', view: 'flows', defs: { x: def('step', [{ name: 'el', type: 'element' }, { name: 'sub', type: 'subflow' }]), if: def('if'), else: def('else'), elseIf: def('elseIf') } });
});

test('renaming another flow leaves the breakpoints where they belong', async () => {
  file('A', [s('a')]); file('B', [s('b')]); kept.set('breaks:A', '["a"]'); kept.set('breaks:B', '["b"]');
  await S.openFlow('A'); await S.closeFlow(); await S.renameFlow('B', 'C');
  expect(kept.get('breaks:C')).toBe('["b"]'); expect(kept.has('breaks:B')).toBe(false); expect(kept.get('breaks:A')).toBe('["a"]');
});

test('a run of another flow does not write into the open one', async () => {
  file('A', [s('a')]); await S.openFlow('A');
  event('run', { state: 'started', flow: 'B', at: '' });
  event('steps', { events: [{ kind: 'log', text: 'von B' }, { kind: 'stepDone', step: 'a', ms: 5 }], vars: { X: 1 } });
  event('run', { state: 'finished', flow: 'B', ok: false, error: 'kaputt', ms: 1, at: '' });
  expect(get()).toMatchObject({ log: [], vars: {}, times: {}, result: null, run: null });
  expect(get().toasts.at(-1)!.text).toContain('kaputt');
});
test('a trigger that starts the open flow begins with a clean log', async () => {
  file('A', [s('a')]); await S.openFlow('A');
  for (const n of [1, 2]) {
    event('run', { state: 'started', flow: 'A', at: '' });
    event('steps', { events: [{ kind: 'log', text: 'Lauf ' + n }], vars: { ['V' + n]: 1 } });
    event('run', { state: 'finished', flow: 'A', ok: true, ms: 1, at: '' });
  }
  expect(get().log.map(l => l.text)).toEqual(['Gestartet', 'Lauf 2', 'Fertig in 1 ms']);
  expect(Object.keys(get().vars)).toEqual(['V2']);
});
test('opening the flow that runs keeps what it has said so far', async () => {
  file('A', [s('a')]);
  event('run', { state: 'started', flow: 'A', at: '' });
  event('steps', { events: [{ kind: 'log', text: 'eins' }], vars: {} });
  await S.openFlow('A');
  event('steps', { events: [{ kind: 'log', text: 'zwei' }], vars: {} });
  expect(get().log.map(l => l.text)).toEqual(['Gestartet', 'eins', 'zwei']);
});

test('a flow renamed while it runs stays the running one', async () => {
  file('A', [s('a')]); await S.openFlow('A');
  event('run', { state: 'started', flow: 'A', at: '' });
  await S.renameFlow('A', 'B');
  expect(get().run!.flow).toBe('B');
  event('run', { state: 'finished', flow: 'A', ok: true, ms: 1, at: '' });
  expect(get().result!.ok).toBe(true); expect(get().toasts).toEqual([]);
});

test('a flow that cannot be saved stays open and is saved later', async () => {
  vi.useFakeTimers(); file('A', [s('a')]); file('B', []); await S.openFlow('A');
  fail['flow.save'] = 'Datenträger voll';
  S.editStep('a', x => ({ ...x, disabled: true }));
  await S.closeFlow(); expect(get().doc?.flow.name).toBe('A'); expect(get().view).toBe('designer');
  await S.openFlow('B'); expect(get().doc!.flow.name).toBe('A');
  await S.start(); expect(sent.some(x => x[0] === 'run.start')).toBe(false);
  delete fail['flow.save'];
  await vi.advanceTimersByTimeAsync(10_000);
  expect(files.A.flow.subflows[0].steps[0].disabled).toBe(true); expect(get().saving).toBe(false);
});
test('a flow that cannot be saved can still be left', async () => {
  file('A', [s('a')]); await S.openFlow('A');
  fail['flow.save'] = 'Datenträger voll'; S.editStep('a', x => ({ ...x, disabled: true }));
  await S.closeFlow(); get().toasts.at(-1)!.action!.run();
  await vi.waitFor(() => expect(get()).toMatchObject({ doc: null, view: 'flows', saving: false }));
  delete fail['flow.save']; await S.openFlow('A'); await S.closeFlow(); expect(get().doc).toBe(null);
});

test('an edit during a rename does not bring the old file back', async () => {
  vi.useFakeTimers(); file('A', [s('a')]); await S.openFlow('A');
  let go = () => {}; wait['flow.rename'] = new Promise<void>(r => { go = r; });
  const done = S.renameFlow('A', 'B'); await vi.advanceTimersByTimeAsync(1);
  S.editStep('a', x => ({ ...x, disabled: true })); await vi.advanceTimersByTimeAsync(1000);
  go(); await done; await vi.advanceTimersByTimeAsync(1000);
  expect(Object.keys(files)).toEqual(['B']); expect(files.B.flow.subflows[0].steps[0].disabled).toBe(true);
});

test('moving with the keyboard jumps over an If and its branches', async () => {
  file('A', IF); await S.openFlow('A');
  set({ sel: ['a'] }); S.nudge(1); expect(ids()).toBe('i(b) e(c) a f');
  S.nudge(-1); expect(ids()).toBe('a i(b) e(c) f');
  set({ sel: ['f'] }); S.nudge(-1); expect(ids()).toBe('a f i(b) e(c)');
});
test('a branch moved with the keyboard stays with its If', async () => {
  file('A', [s('i', 'if'), s('1', 'elseIf'), s('2', 'elseIf'), s('e', 'else'), s('f')]); await S.openFlow('A');
  set({ sel: ['1'] }); S.nudge(-1); expect(ids()).toBe('i 1 2 e f');
  S.nudge(1); expect(ids()).toBe('i 2 1 e f'); S.nudge(1); expect(ids()).toBe('i 2 1 e f');
  set({ sel: ['e'] }); S.nudge(1); S.nudge(-1); expect(ids()).toBe('i 2 1 e f');
});

test('nothing is dropped between an If and its Else', async () => {
  file('A', IF); await S.openFlow('A');
  S.moveSteps(['f'], { parent: null, index: 2 }); expect(ids()).toBe('a i(b) e(c) f');
  S.moveSteps(['a'], { parent: null, index: 2 }); expect(ids()).toBe('i(b) e(c) a f');
  S.addAction('x', { parent: null, index: 1 }); expect(main()[2].action).toBe('x');
  S.addAction('elseIf', { parent: null, index: 1 }); expect(main()[1].action).toBe('elseIf');
});

test('a copy goes behind the last selected step, whatever was clicked first', async () => {
  file('A', [s('a'), s('b'), s('c')]); await S.openFlow('A');
  set({ sel: ['b', 'a'] }); S.duplicateSteps();
  expect(ids().split(' ').map(i => (i.length > 1 ? '+' : i)).join(' ')).toBe('a b + + c');
});

test('pasted steps bring their own element, even when the name is taken', async () => {
  file('A', [s('a')], [el('Knopf', 'old')]); await S.openFlow('A');
  expect(S.paste(JSON.stringify({ ablaufpilot: 1, steps: [s('n', 'x', { el: 'knopf' })], elements: [el('Knopf', 'new')] }))).toBe(true);
  const [old, fresh] = get().doc!.elements;
  expect([old.selector, fresh.selector]).toEqual(['old', 'new']); expect(fresh.name).not.toBe('Knopf'); expect(main()[1].params.el).toBe(fresh.name); expect(fresh.id).not.toBe('Knopfnew');
  S.paste(JSON.stringify({ ablaufpilot: 1, steps: [s('n', 'x', { el: 'Knopf' })], elements: [el('Knopf', 'old')] }));
  expect(get().doc!.elements).toHaveLength(2); expect(main()[2].params.el).toBe('Knopf');
});

test('text that only looks like copied steps is refused', async () => {
  file('A', [s('a')]); await S.openFlow('A');
  for (const steps of [[null], ['x'], [{ id: '1' }], [{ action: 'x', children: [3] }]]) { set({ toasts: [] }); S.paste(JSON.stringify({ ablaufpilot: 1, steps })); expect(main()).toHaveLength(1); expect(get().toasts).toHaveLength(1); }
  expect(S.paste(JSON.stringify({ ablaufpilot: 1, steps: [{ action: 'x' }] }))).toBe(true);
  expect(main()[1].params).toEqual({});
});

test('names are the same whether large or small letters', async () => {
  file('A', [s('a', 'x', { sub: 'HILFE', el: 'KNOPF' })], [el('Knopf', 's')]); files.A.flow.subflows.push({ name: 'Hilfe', steps: [] }, { name: 'subflow1', steps: [] });
  await S.openFlow('A'); S.renameSubflow('Hilfe', 'Neu'); expect(main()[0].params.sub).toBe('Neu');
  expect(S.renameUses('element', 'Knopf', 'K2', get().doc!).flow.subflows[0].steps[0].params.el).toBe('K2');
  expect(S.pack(['a'])!.elements).toHaveLength(1);
  S.addSubflow(); expect(get().sub).toBe('Subflow2');
});

test('the keys for running leave the run of another flow alone', async () => {
  file('A', [s('a')]); await S.openFlow('A');
  event('run', { state: 'started', flow: 'B', at: '' });
  await S.playPause(); await S.stepOnce(); expect(sent.filter(x => x[0].startsWith('run.'))).toEqual([]);
  event('run', { state: 'finished', flow: 'B', ok: true, ms: 1, at: '' });
});

test('closing the window saves what was typed last', async () => {
  file('A', [s('a')]); await S.openFlow('A'); S.editStep('a', x => ({ ...x, disabled: true }));
  event('closing', {}); await vi.waitFor(() => expect(sent.at(-1)).toEqual(['closing.done', { ok: true }]));
  expect(files.A.flow.subflows[0].steps[0].disabled).toBe(true);
  fail['flow.save'] = 'Datenträger voll'; S.editStep('a', x => ({ ...x, disabled: false }));
  event('closing', {}); await vi.waitFor(() => expect(sent.at(-1)).toEqual(['closing.done', { ok: false }]));
  expect(get().toasts.at(-1)!.action).toBeTruthy(); get().toasts.at(-1)!.action!.run();
});

test('switching an If off takes its branches along', async () => {
  file('A', IF); await S.openFlow('A'); set({ sel: ['i'] }); S.toggleSteps();
  expect(main().map(x => !!x.disabled)).toEqual([false, true, true, false]); S.toggleSteps(); expect(main().some(x => x.disabled)).toBe(false);
});

test('moving a mixed selection never takes an Else away from its If', async () => {
  file('A', [s('a'), s('i', 'if'), s('k', 'elseIf'), s('e', 'else'), s('z'), s('y')]); await S.openFlow('A'); const was = ids();
  for (const sel of [['e', 'z', 'a'], ['a', 'e'], ['z', 'k']]) for (const d of [-1, 1] as const) { set({ sel }); S.nudge(d); expect(ids()).toBe(was); }
  set({ sel: ['z', 'y'] }); S.nudge(-1); expect(ids()).toBe('a z y i k e');
});

test('pasting works after a pause has switched to a subflow', async () => {
  file('A', [s('a')]); files.A.flow.subflows.push({ name: 'Sub', steps: [s('u')] }); await S.openFlow('A'); set({ sel: ['a'] });
  event('run', { state: 'started', flow: 'A', at: '' }); event('steps', { events: [{ kind: 'paused', step: 'u' }], vars: {} }); await new Promise(r => setTimeout(r, 5));
  expect(get().sub).toBe('Sub'); expect(get().sel).toEqual([]);
  set({ sel: ['a'] }); expect(S.paste(JSON.stringify({ ablaufpilot: 1, steps: [{ action: 'x' }], elements: [] }))).toBe(true);
  expect(get().doc!.flow.subflows[1].steps).toHaveLength(2);
});

test('pasted steps with crossed element names keep their own elements', async () => {
  file('B', [], [el('OK 2', 's1')]); await S.openFlow('B');
  S.paste(JSON.stringify({ ablaufpilot: 1, steps: [s('1', 'x', { el: 'OK' }), s('2', 'x', { el: 'OK 2' })], elements: [el('OK', 's1'), el('OK 2', 's2')] }));
  expect(main().map(x => get().doc!.elements.find(e => e.name === x.params.el)!.selector)).toEqual(['s1', 's2']);
});

test('a new action lands behind a selected switch, not inside it', async () => {
  file('A', [s('w', 'sw', {}, [s('c', 'cs')]), s('z')]); set({ defs: { x: { ...def('step'), id: 'x' }, sw: def('switch'), cs: def('case') } }); await S.openFlow('A');
  set({ sel: ['w'] }); S.addAction('x'); expect(main().map(x => x.action)).toEqual(['sw', 'x', 'x']); expect(main()[0].children).toHaveLength(1);
});

test('a hotkey is stored as the key that was pressed, whatever the layout', async () => {
  const { hotkeyOf } = await import('./hotkey'), none = { ctrlKey: false, altKey: false, shiftKey: false, metaKey: false };
  // The German Z key: code KeyY, keyCode 90.
  expect(hotkeyOf({ ...none, keyCode: 90, ctrlKey: true, altKey: true, code: 'KeyY' } as any)).toBe('Ctrl+Alt+Z');
  expect(hotkeyOf({ ...none, keyCode: 122, shiftKey: true })).toBe('Shift+F11'); expect(hotkeyOf({ ...none, keyCode: 17, ctrlKey: true })).toBe(null);
});
