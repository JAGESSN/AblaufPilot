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

// ---- dragging: every row is 40 high, so row 2 begins at 80
const { locate } = await import('./drag'), { rows } = await import('./tree');
const aim = (y: number, action = 'x') => {
  const list = rows(main(), S.shapeOf, get().closed), box = (top: number, height: number) => ({ left: 0, right: 500, top, height, bottom: top + height }) as DOMRect;
  g.document.getElementById = () => ({ getBoundingClientRect: () => box(0, 1000) });
  g.document.querySelectorAll = () => list.map((r, i) => ({ getBoundingClientRect: () => box(i * 40, 40), dataset: {
    row: r.kind, step: r.step.id, parent: r.kind === 'empty' ? r.step.id : r.loc.parent ?? '', index: r.loc.index, kids: r.step.children?.length ?? 0, pad: 40 + r.depth * 24, last: r.last ? 1 : undefined,
    open: S.shapeOf(r.step.action) !== 'step' && !get().closed.has(r.step.id) ? 1 : undefined, branch: S.shapeOf(r.step.action) === 'else' ? 1 : undefined } }));
  return locate(10, y, s('', action))!;
};
test('next to a collapsed If the line shows where the step lands', async () => {
  file('A', [s('a'), s('i', 'if', {}, [s('b')]), s('e', 'else', {}, [s('c')]), s('f')]); await S.openFlow('A'); set({ closed: new Set(['i']) });
  // Rows: a, i (collapsed), e, c, end of e, f. Behind the If means behind the Else.
  for (const y of [79, 81]) expect(aim(y)).toMatchObject({ y: 200, x: 40, loc: { parent: null, index: 3 } });
  S.moveSteps(['a'], aim(79).loc); expect(ids()).toBe('i(b) e(c) a f');
  expect(aim(39, 'else')).toMatchObject({ y: 40, loc: { parent: null, index: 1 } });
  file('A', [s('i', 'if'), s('e', 'else')]); S.useStore.setState({ doc: files.A, closed: new Set(['i', 'e']) }); expect(aim(39)).toMatchObject({ y: 80, loc: { parent: null, index: 2 } });
});

const SW = () => [s('w', 'sw', {}, [s('c', 'cs', {}, [s('p')]), s('d', 'cs')]), s('z')];
const clip = (...steps: object[]) => JSON.stringify({ ablaufpilot: 1, steps, elements: [] });
/** New ids are random, so only the actions are compared. */
const acts = (l = main()): string => l.map(x => (x.id.length === 1 ? x.id : x.action) + (x.children?.length ? '(' + acts(x.children) + ')' : '')).join(' ');
test('pasted and recorded steps go into the selected case or behind the switch', async () => {
  file('A', SW()); await S.openFlow('A');
  set({ sel: ['c'], closed: new Set(['c']) }); S.paste(clip({ action: 'x' }, { action: 'if' })); expect(acts()).toBe('w(c(x if p) d) z'); expect(get().closed.has('c')).toBe(false); S.undo();
  set({ sel: ['w'] }); S.paste(clip({ action: 'x' })); expect(acts()).toBe('w(c(p) d) x z'); S.undo();
  say.record = { steps: [s('n1')], elements: [] }; set({ sel: ['d'] }); await S.record('desktop'); expect(acts()).toBe('w(c(p) d(x)) z'); S.undo();
  set({ sel: ['c'] }); S.paste(clip({ action: 'cs' })); expect(acts()).toBe('w(c(p) cs d) z'); S.undo();
  set({ sel: ['c'] }); S.duplicateSteps(); expect(acts()).toBe('w(c(p) cs(x) d) z');
});
test('only cases are dropped directly into a switch, and the line shows it', async () => {
  file('A', SW()); await S.openFlow('A');
  // Rows: w, c, p, end of c, d, hole of d, end of d, end of w, z.
  expect(aim(39)).toMatchObject({ y: 320, loc: { parent: null, index: 1 } }); expect(aim(39, 'cs')).toMatchObject({ y: 40, loc: { parent: 'w', index: 0 } });
  expect(aim(159)).toMatchObject({ y: 120, x: 88, loc: { parent: 'c', index: 1 } }); expect(aim(281)).toMatchObject({ y: 220, inside: true, loc: { parent: 'd', index: 0 } });
  S.moveSteps(['z'], aim(159).loc); expect(acts()).toBe('w(c(p z) d)'); S.undo();
  S.moveSteps(['z'], { parent: 'w', index: 1 }); expect(acts()).toBe('w(c(p z) d)'); S.undo(); S.moveSteps(['p'], { parent: 'w', index: 0 }); expect(acts()).toBe('w(c d) p z'); S.undo();
  S.moveSteps(['d'], aim(39, 'cs').loc); expect(acts()).toBe('w(d c(p)) z'); S.undo();
  S.addAction('x', { parent: 'w', index: 2 }); expect(acts()).toBe('w(c(p) d(x)) z');
});

const off = () => S.editStep('a', x => ({ ...x, disabled: !x.disabled }));
test('a flow that cannot be saved says each time why it does not start or get its new name', async () => {
  file('A', [s('a')]); await S.openFlow('A'); fail['flow.save'] = 'Datenträger voll'; off(); await S.flush(); set({ toasts: [] });
  await S.start(); expect(get().toasts.at(-1)!.text).toMatch(/startet.*nicht.*Datenträger voll/); set({ toasts: [] });
  await S.renameFlow('A', 'B'); expect(get().toasts.at(-1)!.text).toMatch(/nicht umbenannt.*Datenträger voll/);
  expect(sent.some(x => x[0] === 'run.start' || x[0] === 'flow.rename')).toBe(false);
  fail = {}; off(); expect(await S.flush()).toBe(true);
});

test('a pasted step keeps its element when another one has the same selector', async () => {
  const el = (name: string, selector: string, kind = 'web') => ({ id: name + selector, name, kind, selector }) as UiElement;
  const put = (name: string, e: UiElement) => { S.paste(JSON.stringify({ ablaufpilot: 1, steps: [s('1', 'x', { el: name })], elements: [e] })); return main().find(x => x.id === get().sel[0])!.params.el; };
  file('A', [s('a')], [el('OK', 's'), el('OK 2', 's'), el('Leer', ''), el('Feld', 's', 'desktop')]); await S.openFlow('A');
  expect(put('OK 2', el('OK 2', 's'))).toBe('OK 2'); expect(put('Weiter', el('Weiter', 's'))).toBe('OK'); expect(put('leer', el('leer', ''))).toBe('Leer'); expect(get().doc!.elements).toHaveLength(4);
  expect(put('Neu', el('Neu', ''))).toBe('Neu'); expect(get().doc!.elements).toHaveLength(5);
});

/** The title field: its name counts when it loses the focus. */
const typed = (to: string) => { const field = { matches: () => true, blur: () => { g.document.activeElement = null; void S.renameFlow(get().doc!.flow.name, to); } }; g.document.activeElement = field; };
test('closing the window keeps a name that is still being typed', async () => {
  file('A', [s('a')]); await S.openFlow('A'); off(); typed('B');
  wait['flow.rename'] = new Promise(r => setTimeout(r, 30));
  event('closing', {}); await vi.waitFor(() => expect(sent.at(-1)).toEqual(['closing.done', { ok: true }]));
  expect(Object.keys(files)).toEqual(['B']); expect(files.B.flow.subflows[0].steps[0].disabled).toBe(true);
  // A name that is refused is told once, the second try closes.
  fail['flow.rename'] = 'gibt es schon'; typed('C'); event('closing', {}); await vi.waitFor(() => expect(sent.at(-1)).toEqual(['closing.done', { ok: false }]));
  expect(get().toasts.at(-1)!.text).toBe('gibt es schon'); event('closing', {}); await vi.waitFor(() => expect(sent.at(-1)).toEqual(['closing.done', { ok: true }]));
});

test('a start right after typing a new name runs the flow under that name', async () => {
  file('A', [s('a')]); await S.openFlow('A'); const ran = () => sent.filter(x => x[0] === 'run.start').map(x => x[1].name);
  off(); void S.renameFlow('A', 'B'); await S.start(); expect(ran()).toEqual(['B']);
  typed('C'); await S.start(); expect(ran()).toEqual(['B', 'C']);
  await S.closeFlow(); await S.start({}, 'X'); expect(ran()).toEqual(['B', 'C', 'X']);
});

test('a finished download leaves alone what was chosen meanwhile', async () => {
  const ai = { provider: 'ollama', url: '', model: 'alt', stepwise: false, online: 'claude', models: {}, ownUrl: '', ownStepwise: false }, put = (p: object) => set(x => ({ settings: { ...x.settings, ai: { ...ai, ...p } } })), now = () => get().settings.ai;
  put({}); S.takeModel('neu', ai); expect(now()).toMatchObject({ model: 'neu', stepwise: true });
  put({ model: 'meins' }); S.takeModel('neu', ai); expect(now()).toMatchObject({ model: 'meins', stepwise: false });
  put({ provider: 'claude' }); S.takeModel('neu', ai); expect(now()).toMatchObject({ provider: 'claude', model: 'alt' });
  put({ stepwise: false }); S.takeModel('neu', { ...ai, stepwise: true }); expect(now()).toMatchObject({ model: 'neu', stepwise: false });
});

test('each provider keeps its model', () => {
  let ai: Parameters<typeof S.toProvider>[0] = { provider: 'ollama', url: '', model: 'gemma', stepwise: true, online: 'claude', models: {}, ownUrl: '', ownStepwise: false };
  const go = (p: string) => (ai = { ...ai, ...S.toProvider(ai, p) });
  expect(go('openrouter')).toMatchObject({ provider: 'openrouter', model: '', online: 'openrouter' }); ai = { ...ai, model: 'a/b' };
  expect(go('off')).toMatchObject({ model: '', online: 'openrouter' });
  expect(go('ollama').model).toBe('gemma'); expect(go(ai.online).model).toBe('a/b');
  expect(go('own')).toMatchObject({ provider: 'own', online: 'openrouter', model: '' });
  expect(['off', 'ollama', 'own', 'claude', 'groq'].map(S.whereOf)).toEqual(['off', 'ollama', 'own', 'online', 'online']);
});

test('no new flow is created while the open one cannot be left', async () => {
  file('A', [s('a')]); await S.openFlow('A'); fail['flow.save'] = 'Datenträger voll'; off();
  await S.createFlow(); expect(sent.some(x => x[0] === 'flow.create')).toBe(false); expect(get().doc!.flow.name).toBe('A'); expect(get().toasts.at(-1)!.action).toBeTruthy();
  fail = {}; off(); file('Neuer Flow', []); await S.createFlow(); expect(get().doc!.flow.name).toBe('Neuer Flow');
});

test('a flow an agent has removed no longer blocks opening and closing', async () => {
  file('A', [s('a')]); file('B', [s('b')]); await S.openFlow('A'); fail['flow.save'] = 'Datenträger voll'; off(); await S.flush();
  event('flow.removed', { name: 'A' }); expect(get()).toMatchObject({ doc: null, view: 'flows', saving: false });
  event('closing', {}); await vi.waitFor(() => expect(sent.at(-1)).toEqual(['closing.done', { ok: true }]));
  await S.openFlow('B'); expect(get().doc?.flow.name).toBe('B'); set({ toasts: [] }); S.editStep('b', x => ({ ...x, disabled: true })); await S.flush(); expect(get().toasts.at(-1)?.text).toBe('Datenträger voll');
});

test('a doubled percent sign is shown as one and marks no variable', async () => {
  const { rich } = await import('./Steps'), show = (x: string) => rich(x).map((p: any) => (typeof p === 'string' ? p : '[' + p.props.children + ']')).join('');
  expect(show('C:\\50%% A\\20%% B.txt')).toBe('C:\\50% A\\20% B.txt'); expect(show('%Ordner%\\100%%%Name%%%')).toBe('[Ordner]\\100%[Name]%'); expect(show('5 % offen')).toBe('5 % offen');
});

test('cases and other steps that come together each go where they may stand', async () => {
  const load = async () => { file('A', [s('w', 'sw', {}, [s('k1', 'cs', {}, [s('i')]), s('k2', 'cs')]), s('n'), s('m')]); set({ doc: null }); await S.openFlow('A'); };
  const shapes = (l = main()): string => l.map(x => x.action + (x.children?.length ? '(' + shapes(x.children) + ')' : '')).join(' ');
  await load(); const both = JSON.stringify(S.pack(['k2', 'n'])), turned = JSON.stringify({ ablaufpilot: 1, steps: [s('n'), s('k', 'cs')], elements: [] });
  set({ sel: ['k1'] }); S.paste(both); expect(shapes()).toBe('sw(cs(x x) cs cs) x x');
  await load(); set({ sel: ['i'] }); S.paste(turned); expect(shapes()).toBe('sw(cs(x x) cs cs) x x');
  await load(); S.moveSteps(['k2', 'm'], { parent: 'w', index: 0 }); expect(ids()).toBe('w(k2 k1(i)) m n');
});

test('a run that ends while the page starts is not shown as running', async () => {
  let go = () => {}; wait.init = new Promise<void>(r => { go = r; });
  const ready = start({ flow: 'A', at: '08:00:00.000' }); event('run', { state: 'finished', flow: 'A', ok: true, ms: 1, at: '' }); go(); await ready;
  expect(get().run).toBeNull();
});

test('a flow that calls itself keeps doing so under its new name', async () => {
  set({ defs: { ...defs, run: def('step', [{ name: 'flow', type: 'flow' }]) } });
  file('Alt', [s('r', 'run', { flow: ' alt' }), s('q', 'run', { flow: 'Anderer' })]); await S.openFlow('Alt'); S.editStep('q', x => ({ ...x, disabled: true }));
  await S.renameFlow('Alt', 'Neu'); S.editStep('q', x => ({ ...x, params: { flow: 'Dritter' } })); expect(main().map(x => x.params.flow)).toEqual(['Neu', 'Dritter']);
  S.undo(); S.undo(); expect(main().map(x => x.params.flow)).toEqual(['Neu', 'Anderer']);
});

test('a variable written in two ways is listed once', async () => {
  set({ defs: { ...defs, v: def('step', [{ name: 'name', type: 'variable' }]) } });
  file('A', [s('a', 'v', { name: 'summe' }), s('b', 'v', { name: 'SUMME' }), s('c', 'v', { name: 'Rest' })]); files.A.flow.variables = [{ name: 'Summe', direction: 'in', default: '', description: '', sensitive: false }];
  await S.openFlow('A'); expect(S.variableNames(get().doc!)).toEqual(['Rest', 'Summe']);
});

test('a doubled or empty name of an input is a problem', () => {
  const l = ['Kunde', 'kunde', '', 'Ort'].map(name => ({ name, direction: 'in', default: '', description: '', sensitive: false }) as const);
  expect(l.map((_, i) => !!S.nameProblem(l as any, i))).toEqual([true, true, true, false]);
});

test('a proposed change replaces the flow in one step and only on the state it was made for', async () => {
  file('A', [s('a', 'x', { t: '1' }), s('b')]); await S.openFlow('A');
  const base = S.printOf(get().doc!.flow), next = { ...get().doc!.flow, name: 'other', subflows: [{ name: 'Main', steps: [s('a', 'x', { t: '2' }), s('n', 'if', {}, [s('b')])] }] };
  expect(S.applyEdit(base, next, 'Main')).toBe(true);
  expect(ids()).toBe('a n(b)'); expect(get().sel).toEqual(['a', 'n']); expect(get().doc!.flow.name).toBe('A');
  // The same proposal does not fit any more, after taking it back it does.
  expect(S.applyEdit(base, next, 'Main')).toBe(false);
  S.undo(); expect(ids()).toBe('a b'); expect(S.applyEdit(base, next, 'Main')).toBe(true);
});
test('a further wish builds on a proposal that is not in the flow yet', async () => {
  const a = { text: '', variables: [{ name: 'V', direction: 'in', default: '', description: '', sensitive: false }], steps: [s('p')], notes: [], risky: false } as any;
  expect(S.withAnswer(a).subflows[0].steps).toMatchObject([{ action: 'x' }]);
  file('A', [s('a'), s('b')]); await S.openFlow('A'); set({ sel: ['a'] });
  const f = S.withAnswer(a);
  expect(f.subflows[0].steps.map(x => x.id)).toEqual(['a', expect.any(String), 'b']); expect(f.variables.map(v => v.name)).toEqual(['V']);
  expect(ids()).toBe('a b'); expect(S.withAnswer({ ...a, edited: next(f) })).toBe(next(f));
});
const next = (f: any) => f;

test('a password in a step is hidden in lists, a variable is not', () => {
  expect(S.veil('password', 'Geheim1')).toBe('•••'); expect(S.veil('password', 'a%X%')).toBe('•••');
  expect(S.veil('password', '%Kennwort%')).toBe('%Kennwort%'); expect(S.veil('password', '')).toBe(''); expect(S.veil('text', 'Geheim1')).toBe('Geheim1');
});

test('undoing the rename of a subflow keeps that subflow open', async () => {
  file('A', [s('a')]); files.A.flow.subflows.push({ name: 'S1', steps: [s('b')] });
  await S.openFlow('A'); set({ sub: 'S1', sel: ['b'] }); S.renameSubflow('S1', 'Neu'); expect(get().sub).toBe('Neu');
  S.undo(); expect(get()).toMatchObject({ sub: 'S1', sel: ['b'] }); S.redo(); expect(get().sub).toBe('Neu');
  S.addSubflow(); S.undo(); expect(get().sub).toBe('Main');
});
test('the state of an update reaches the page', async () => {
  await start(null); expect(get().update.can).toBe(false);
  event('update', { can: true, locked: false, stage: 'loading', version: '9.0.0', percent: 40 }); expect(get().update).toMatchObject({ stage: 'loading', percent: 40 });
});
