import { create } from 'zustand';
import { call, on } from './bridge';
import { all, copyOf, find, fit, holds, insert, isBranch, move, newId, placeFor, put, remove, update, withBranches, type Loc } from './tree';
import type { ActionDef, AgentRequest, AiAnswer, Flow, FlowInfo, FlowVar, GroupDef, Issue, LogLine, Preview, Settings, Step, Text2, UiElement, UpdateState } from './types';

export interface Doc { flow: Flow; elements: UiElement[] }
export interface Run { flow: string; state: 'running' | 'paused'; current?: string }
export interface Result { ok: boolean; cancelled: boolean; error?: string; errorStep?: string; ms: number }
export interface Toast { id: number; text: string; bad: boolean; action?: { label: string; run: () => void } }
export type View = 'flows' | 'triggers' | 'history' | 'designer' | 'settings';
export type Side = 'step' | 'vars' | 'elements' | 'ai';

interface State {
  ready: boolean; version: string; groups: GroupDef[]; defs: Record<string, ActionDef>; list: ActionDef[]; functions: string[]; home: { data: string; flows: string; portable: boolean; stuck: boolean; earlier: number }; providers: { id: string; name: string }[];
  settings: Settings; update: UpdateState; flows: FlowInfo[]; view: View;
  doc: Doc | null; past: Doc[]; future: Doc[]; sub: string; sel: string[]; closed: Set<string>; issues: Issue[]; saving: boolean;
  breaks: Set<string>; run: Run | null; result: Result | null; times: Record<string, number>; log: LogLine[]; vars: Record<string, Preview>;
  side: Side; drawer: 'log' | 'issues' | null; palette: boolean; fresh: boolean; toasts: Toast[];
  /** Questions of agents, and a counter that grows when triggers changed outside the page. */
  requests: AgentRequest[]; triggers: number;
}
export const useStore = create<State>(() => ({
  ready: false, version: '', groups: [], defs: {}, list: [], functions: [], home: { data: '', flows: '', portable: false, stuck: false, earlier: 0 }, providers: [], settings: { language: 'de', theme: 'system', stepDelayMs: 0, keepInTray: true, updates: { mode: 'unasked', skipped: '' }, agents: { enabled: false, level: 'ask' }, ai: { provider: 'off', url: '', model: '', stepwise: true, online: 'claude', models: {}, ownUrl: '', ownStepwise: false } }, update: { can: false, locked: false, stage: 'idle', percent: 0 }, flows: [], view: 'flows',
  doc: null, past: [], future: [], sub: 'Main', sel: [], closed: new Set(), issues: [], saving: false,
  breaks: new Set(), run: null, result: null, times: {}, log: [], vars: {}, side: 'step', drawer: null, palette: false, fresh: false, toasts: [], requests: [], triggers: 0,
}));
const get = useStore.getState, set = useStore.setState;

export const secs = (ms: number) => (ms < 1000 ? Math.round(ms) + ' ms' : (ms / 1000).toFixed(1).replace('.', t(',', '.')) + ' s');
export const t = (de: string, en: string) => (get().settings.language === 'en' ? en : de);
export const tx = (x: Text2) => t(x.de, x.en);
export const shapeOf = (action: string) => get().defs[action]?.shape;
/** A password typed into an action is not shown in lists, a variable is. */
export const veil = (param: string, v: string) => (param === 'password' && v && !/^(%[^%\s]+%)+$/.test(v) ? '•••' : v);
export const subName = (n: string) => (n === 'Main' ? t('Haupt', 'Main') : n);

// ---- messages
let toastId = 0;
export function toast(text: string, bad = false, action?: Toast['action']) {
  const id = ++toastId;
  set(s => ({ toasts: [...s.toasts.slice(-2), { id, text, bad, action }] }));
  setTimeout(() => dismiss(id), bad ? 8000 : 5000);
}
export const dismiss = (id: number) => set(s => ({ toasts: s.toasts.filter(x => x.id !== id) }));
/** Runs a host call and shows its error, if any. */
export async function ask<T>(method: string, args: object = {}): Promise<T | undefined> {
  try { return await call<T>(method, args); } catch (e) { toast((e as Error).message, true); return undefined; }
}

/** While something is still on its way, the same request again (a double click, a key pressed twice) joins it. */
const going = new Map<string, Promise<unknown>>();
export function once<T>(what: string, f: () => Promise<T>): Promise<T> {
  const now = going.get(what) as Promise<T> | undefined;
  if (now) return now;
  const p = f().finally(() => going.delete(what));
  going.set(what, p);
  return p;
}

// ---- start
let told = 0; // what the host has said about runs so far
export async function init() {
  const before = told, d = await call<any>('init');
  set({ ready: true, version: d.version, groups: d.groups, list: d.actions, defs: Object.fromEntries(d.actions.map((a: ActionDef) => [a.id, a])), settings: d.settings, flows: d.flows, functions: d.functions, home: d.home, providers: d.providers ?? [], ...(d.update && { update: d.update }) });
  const was = localStorage.getItem('version');
  if (was && was !== d.version) toast(t(`AblaufPilot läuft jetzt in Version ${d.version}.`, `AblaufPilot is now version ${d.version}.`));
  localStorage.setItem('version', d.version);  // A trigger may have started a flow before this page was ready. What arrived since the question is newer than the answer.
  if (d.run && told === before) { shown = d.run.flow; set({ run: { flow: d.run.flow, state: 'running' }, log: [begun(d.run.at)] }); }
  if (d.home.stuck) toast(t(`Neben der EXE darf AblaufPilot nicht schreiben. Deine Daten liegen deshalb in ${d.home.data}.`, `AblaufPilot may not write next to the EXE. Your data is therefore in ${d.home.data}.`));
  const requests = await ask<AgentRequest[]>('agent.requests');
  if (requests) set({ requests });
}
on('agent.requests', (d: { list: AgentRequest[] }) => set({ requests: d.list }));
on('update', (update: UpdateState) => set({ update }));
on('triggers', () => set(s => ({ triggers: s.triggers + 1 })));
export async function setSettings(p: Partial<Settings>) {
  const settings = { ...get().settings, ...p };
  set({ settings });
  await ask('settings.set', { settings });
  if (p.language && get().doc) check();
}
/** Where the model of the assistant runs. Everything that is not named here is a provider on the internet. */
export const whereOf = (provider: string) => (provider === 'off' || provider === 'ollama' || provider === 'own' ? provider : 'online');
/** Switches the assistant and brings back the model last used there. */
export function toProvider(ai: Settings['ai'], provider: string): Partial<Settings['ai']> {
  const models = { ...ai.models, ...(ai.provider !== 'off' && { [ai.provider]: ai.model }) };
  return { provider, model: models[provider] ?? '', models, ...(whereOf(provider) === 'online' && { online: provider }) };
}
/** Uses a model for the assistant. A download takes minutes, so what was chosen since then wins. was: the settings when it began */
export function takeModel(model: string, was: Settings['ai']) {
  const now = get().settings.ai;
  if (now.provider === 'ollama' && now.model === was.model) void setSettings({ ai: { ...now, model, stepwise: now.stepwise === was.stepwise || now.stepwise } });
}

// ---- flows
/** The flow whose run fills log, variables and times. Another one may run while this one is open. */
let shown = '';
export async function refreshFlows() { const flows = await ask<FlowInfo[]>('flows'); if (flows) set({ flows }); }
export async function openFlow(name: string, fresh = false) {
  const doc = await leave(() => ask<Doc>('flow.load', { name }));
  if (!doc) return;
  const breaks = new Set<string>(JSON.parse(localStorage.getItem('breaks:' + name) ?? '[]'));
  const same = get().run?.flow === name && shown === name;
  shown = name;
  set({ doc, past: [], future: [], sub: 'Main', sel: [], closed: new Set(), issues: [], view: 'designer', breaks, side: 'step', fresh, ...(!same && { result: null, times: {}, log: [], vars: {} }) });
  check();
}
export async function closeFlow(view: View = 'flows') { if (await leave(async () => { await refreshFlows(); return true; })) set({ view, doc: null, drawer: null }); }
export const createFlow = () => once('create', newFlow);
async function newFlow() {
  if (!(await left())) return;
  const names = new Set(get().flows.map(f => f.name.toLowerCase()));
  const name = freeName(t('Neuer Flow', 'New flow'), names);
  const flows = await ask<FlowInfo[]>('flow.create', { name });
  if (flows) { set({ flows }); await openFlow(name, true); }
}
/** False when the last new name was refused. */
let renaming: Promise<boolean> = Promise.resolve(true);
export const renameFlow = (from: string, to: string) => (renaming = rename(from, to.trim()));
async function rename(from: string, to: string) {
  if (!to || to === from) return true;
  if (!(await flush())) { toast(t('Der Flow lässt sich nicht sichern und wird deshalb nicht umbenannt. ', 'The flow cannot be saved and is therefore not renamed. ') + trouble, true); return false; }
  // Saving waits until the new name is known here.
  let ready = () => {};
  pending = new Promise(r => { ready = () => r(true); });
  const flows = await ask<FlowInfo[]>('flow.rename', { name: from, to });
  if (!flows) { ready(); return false; }
  // The host has changed the calls in the files, here the flow may call itself.
  const named = (d: Doc) => { const r = renameUses('flow', from, to, d); return { ...r, flow: { ...r.flow, name: to } }; };
  set(s => ({ flows, ...(s.doc?.flow.name === from && { doc: named(s.doc), past: s.past.map(named), future: s.future.map(named) }), ...(s.run?.flow === from && { run: { ...s.run, flow: to } }) }));
  if (shown === from) shown = to;
  ready();
  const breaks = localStorage.getItem('breaks:' + from);
  if (breaks) localStorage.setItem('breaks:' + to, breaks);
  localStorage.removeItem('breaks:' + from);
  return true;
}
/** Names count when their field loses the focus. False when the name that was being typed is refused. */
async function commit(fields: string) {
  const before = renaming, field = document.activeElement as HTMLElement | null;
  if (field?.matches(fields)) field.blur();
  return (await renaming) || renaming === before;
}
export async function duplicateFlow(name: string) { const flows = await ask<FlowInfo[]>('flow.duplicate', { name }); if (flows) set({ flows }); }
export async function deleteFlow(name: string) {
  const flows = await ask<FlowInfo[]>('flow.delete', { name });
  if (flows) { set({ flows }); toast(t(`„${name}“ liegt jetzt im Papierkorb.`, `"${name}" is now in the recycle bin.`)); }
}

// ---- editing: every change is one undo step, typing in the same field is joined
let lastKey = '', lastAt = 0, timer = 0, pending: Promise<boolean> = Promise.resolve(true), trouble = '';
export function change(f: (d: Doc) => Doc, key = '') {
  const { doc, past } = get();
  if (!doc) return;
  const next = f(doc);
  if (next === doc) return;
  const join = key !== '' && key === lastKey && Date.now() - lastAt < 1500;
  lastKey = key; lastAt = Date.now(); claim(doc.flow.name);
  set({ doc: next, past: join ? past : [...past.slice(-199), doc], future: [], saving: true });
  later();
}
/** Tells the host that this flow is being edited, so a connected agent waits until it is saved. */
let claimed = 0;
function claim(name: string) { if (Date.now() - claimed > 3000 || !get().saving) { claimed = Date.now(); void call('flow.editing', { name }).catch(() => undefined); } }
function later() { clearTimeout(timer); timer = window.setTimeout(() => void save(), 400); }
function save(): Promise<boolean> {
  clearTimeout(timer); timer = 0;
  // One after the other, so an older state never overwrites a newer one.
  pending = pending.then(async () => {
    const doc = get().doc;
    if (!doc) return true;
    try {
      const issues = await call<Issue[]>('flow.save', doc);
      trouble = '';
      if (get().doc?.flow.name === doc.flow.name) set({ issues, saving: get().doc !== doc });
      return true;
    } catch (e) {
      const m = (e as Error).message;
      if (m !== trouble) toast(m, true);
      trouble = m;
      // A locked file or a missing drive often comes back by itself.
      if (get().doc && !timer) timer = window.setTimeout(() => void save(), 5000);
      return false;
    }
  });
  return pending;
}
/** Saves until nothing is open any more: a change may come while an older state is still being written. */
export async function flush() { for (;;) { const p = timer ? save() : pending; if (!(await p)) return false; if (!timer && p === pending) return true; } }
/** Closes the open flow without saving it. */
function drop() { clearTimeout(timer); timer = 0; trouble = ''; pending = Promise.resolve(true); set({ doc: null, view: 'flows', drawer: null, saving: false }); }
/** False when the open flow holds changes that cannot be saved: then it stays open, unless the user gives them up. */
async function left() {
  if (await flush()) return true;
  toast(t('Der Flow ist nicht gesichert. ', 'The flow is not saved. ') + trouble, true, { label: t('Ohne Sichern schließen', 'Close without saving'), run: () => { drop(); void refreshFlows(); } });
  return false;
}
/** Leaves with what comes next. Loading that takes a moment in which the open flow can still be changed. */
async function leave<T>(load: () => Promise<T>): Promise<T | undefined> { for (;;) { if (!(await left())) return undefined; const was = get().doc, r = await load(); if (get().doc === was) return r; } }
/** The window waits for this answer before it closes. */
on('closing', async () => { await call('closing.done', { ok: (await commit('input, textarea')) && (await left()) }); });
/** Shows what was changed outside the page, as one step that can be undone. */
async function adopt(name: string) {
  await refreshFlows();
  if (get().doc?.flow.name !== name) return false;
  const doc = await ask<Doc>('flow.load', { name }), s = get();
  if (!doc || s.doc?.flow.name !== name) return false;
  const sub = doc.flow.subflows.some(x => x.name === s.sub) ? s.sub : 'Main', steps = doc.flow.subflows.find(x => x.name === sub)!.steps;
  lastKey = '';
  set({ doc, past: [...s.past.slice(-199), s.doc], future: [], sub, sel: s.sel.filter(i => find(steps, i)) });
  void check();
  return true;
}
on('flow.changed', async (d: { name: string; by: string }) => {
  const here = await adopt(d.name);
  toast(t(`${d.by} hat „${d.name}“ geändert.`, `${d.by} changed "${d.name}".`), false, here ? { label: t('Rückgängig', 'Undo'), run: undo } : { label: t('Öffnen', 'Open'), run: () => void openFlow(d.name) });
});
on('flow.removed', (d: { name: string }) => {
  if (get().doc?.flow.name === d.name) drop();
  void refreshFlows();
  toast(t(`Ein Agent hat „${d.name}“ in den Papierkorb gelegt.`, `An agent moved "${d.name}" to the recycle bin.`));
});
export async function restoreVersion(name: string, id: string) {
  if (!(await flush())) return;
  if (await ask('flow.restore', { name, id }) === undefined) return;
  await adopt(name);
  toast(t(`„${name}“ ist wieder auf dem früheren Stand.`, `"${name}" is back at the earlier version.`));
}
async function check() { const d = get().doc; const issues = d && await ask<Issue[]>('flow.check', d); if (issues) set({ issues }); }

export function undo() { step('past', 'future'); }
export function redo() { step('future', 'past'); }
function step(from: 'past' | 'future', to: 'past' | 'future') {
  const s = get();
  const d = s[from].at(-1);
  if (!d || !s.doc) return;
  lastKey = ''; claim(s.doc.flow.name);
  // As many as before: then only the name is another one.
  const l = d.flow.subflows, old = s.doc.flow.subflows, sub = l.some(x => x.name === s.sub) ? s.sub : l.length === old.length ? l[old.findIndex(x => x.name === s.sub)]?.name ?? 'Main' : 'Main';
  const steps = d.flow.subflows.find(x => x.name === sub)!.steps;
  set({ doc: d, [from]: s[from].slice(0, -1), [to]: [...s[to], s.doc], sub, sel: s.sel.filter(i => find(steps, i)), saving: true } as Partial<State>);
  later();
}

export const stepsOf = (s: State) => s.doc?.flow.subflows.find(x => x.name === s.sub)?.steps ?? NONE;
const NONE: Step[] = [];
export function edit(f: (l: Step[]) => Step[], key = '') {
  change(d => {
    const { sub } = get();
    const old = d.flow.subflows.find(x => x.name === sub)!;
    const steps = f(old.steps);
    return steps === old.steps ? d : { ...d, flow: { ...d.flow, subflows: d.flow.subflows.map(x => (x === old ? { ...x, steps } : x)) } };
  }, key);
}
export const editStep = (id: string, f: (s: Step) => Step, key = '') => edit(l => update(l, id, f), key && id + key);
export const editFlow = (p: Partial<Flow>, key = '') => change(d => ({ ...d, flow: { ...d.flow, ...p } }), key);

export function addAction(id: string, at?: Loc) {
  const { defs, sel } = get();
  const def = defs[id];
  if (!def) return;
  const s: Step = { id: newId(), action: id, params: {} };
  if (def.shape === 'switch') s.children = [{ id: newId(), action: 'if.case', params: {} }];
  edit(l => insert(l, at ? fit(l, at, s, shapeOf) : placeFor(l, sel.at(-1), def, shapeOf), [s]));
  set({ sel: [s.id], side: 'step' });
  open([s.id]);
}
function open(ids: string[]) {
  const s = get(), closed = new Set(s.closed);
  for (const id of ids) for (let p = find(stepsOf(s), id)?.loc.parent; p; p = find(stepsOf(s), p)?.loc.parent) closed.delete(p);
  if (closed.size !== s.closed.size) set({ closed });
}
const branches = (ids: string[]) => withBranches(stepsOf(get()), new Set(ids), shapeOf);
export function moveSteps(ids: string[], to: Loc) { edit(l => move(l, branches(ids), to, shapeOf)); open(ids); }
export function deleteSteps(ids = get().sel) {
  if (!ids.length) return;
  const l = stepsOf(get()), gone = branches(ids), f = find(l, ids[0])!;
  edit(x => remove(x, gone)[0]);
  const after = find(l, ids[0]) && f.siblings.slice(f.loc.index).find(x => !gone.has(x.id));
  const before = f.siblings.slice(0, f.loc.index).findLast(x => !gone.has(x.id));
  const next = after?.id ?? before?.id ?? f.loc.parent;
  set({ sel: next && find(stepsOf(get()), next) ? [next] : [] });
}
export function duplicateSteps(ids = get().sel) { const p = pack(ids); if (p) place(p.steps, ids); }
export function toggleSteps(ids = get().sel) {
  const l = stepsOf(get()), off = !ids.every(i => find(l, i)?.step.disabled);
  edit(x => [...branches(ids)].reduce((a, i) => update(a, i, s => { const { disabled: _, ...r } = s; return off ? { ...r, disabled: true } : r; }), x));
}
/** Up or down among the siblings, an If together with its branches. */
export function nudge(dir: -1 | 1) {
  const { sel } = get();
  if (!sel.length) return;
  edit(l => {
    const f = find(l, sel[0])!, all = branches(sel), ids = new Set(f.siblings.map(s => s.id).filter(i => all.has(i)));
    const at = f.siblings.map((s, i) => (ids.has(s.id) ? i : -1)).filter(i => i >= 0);
    const sh = (i: number) => shapeOf(f.siblings[i]?.action ?? ''), last = at.at(-1)!;
    // Branches without their If move among themselves only, never together with other steps.
    const lone = (i: number) => { if (!isBranch(sh(i))) return false; while (isBranch(sh(i))) i--; return !ids.has(f.siblings[i]?.id); };
    if (at.some(lone) && !(at.every(lone) && last - at[0] === at.length - 1)) return l;
    let i = dir < 0 ? at[0] - 1 : last + 2;
    if (i < 0 || i > f.siblings.length) return l;
    // A branch changes places with its neighbour branch only, everything else jumps over the whole If.
    if (isBranch(sh(at[0]))) { if (sh(last) === 'else' || sh(dir < 0 ? i : last + 1) !== 'elseIf') return l; }
    else while (isBranch(sh(i))) i += dir;
    return move(l, ids, { parent: f.loc.parent, index: i });
  });
}

// ---- clipboard: readable JSON, with the UI elements the steps use
export function pack(ids = get().sel) {
  const { doc } = get();
  const steps = remove(stepsOf(get()), branches(ids))[1];
  if (!steps.length || !doc) return null;
  const used = new Set(all(steps).flatMap(s => Object.values(s.params)).map(v => v.toLowerCase()));
  return { ablaufpilot: 1, steps, elements: doc.elements.filter(e => used.has(e.name.toLowerCase())) };
}
/** What a flow cannot hold in steps that were written by hand, as the name of the action and its field. */
function flaw(l: unknown): string | undefined {
  if (!Array.isArray(l)) return 'steps';
  const map = (v: unknown) => v === undefined || v === null || (typeof v === 'object' && !Array.isArray(v)), values = (v: unknown) => Object.values(v ?? {});
  const policy = (e: any) => map(e) && (e?.retries ?? 0) === (e?.retries | 0) && ['number', 'undefined'].includes(typeof e?.retryDelay) && ['stop', 'continue', 'goto', 'subflow', undefined].includes(e?.mode) && typeof (e?.target ?? '') === 'string';
  for (const x of l) {
    if (typeof x?.action !== 'string') return 'action';
    const shape = shapeOf(x.action), inner = x.children === undefined ? undefined : flaw(x.children);
    const field = !map(x.params) || values(x.params).some(v => v !== null && typeof v === 'object') ? 'params' : !map(x.outputs) || values(x.outputs).some(v => typeof v !== 'string') ? 'outputs' : !policy(x.onError) ? 'onError'
      : typeof (x.disabled ?? false) !== 'boolean' ? 'disabled' : inner === 'steps' || (shape && !holds(shape) && x.children?.length) ? 'children' : undefined;
    if (field) return x.action + ', ' + field;
    if (inner) return inner;
  }
}
/** False when the text is something else. Steps that make no sense are refused with a message. */
export function paste(text: string): boolean {
  let d: { ablaufpilot?: number; steps?: unknown; elements?: unknown };
  try { d = JSON.parse(text); } catch { return false; }
  if (d?.ablaufpilot !== 1) return false;
  const bad = flaw(d.steps);
  if (bad) { toast(t(`Es wurde nichts eingefügt, weil eine Angabe in den Aktionen nicht passt (${bad}).`, `Nothing was pasted because a value in the actions does not fit (${bad}).`), true); return true; }
  const tidy = (l: any[]): Step[] => l.map(x => ({ id: '', action: x.action, params: Object.fromEntries(Object.entries(x.params ?? {}).map(([k, v]) => [k, String(v ?? '')])), ...(x.outputs && { outputs: x.outputs }), ...(x.onError && { onError: { retries: 0, retryDelay: 2, mode: 'stop', ...x.onError } }), ...(x.disabled && { disabled: true }), ...(x.children && { children: tidy(x.children) }) }));
  const own = get().doc?.elements ?? [], came = (Array.isArray(d.elements) ? d.elements : []).filter((e): e is UiElement => typeof e?.name === 'string' && typeof e.selector === 'string' && ['desktop', 'web', 'sap', undefined].includes(e.kind)), names = new Set([...own, ...came].map(e => e.name.toLowerCase())), fresh: UiElement[] = [];
  let steps = tidy(d.steps as any[]);
  // First to marks and then to the new names, so one renaming never catches the result of another.
  const later: [string, string][] = [];
  for (const e of came) {
    // Two elements may share a selector, then the name decides. Empty selectors say nothing.
    const equal = own.filter(x => x.kind === e.kind && x.selector === e.selector), same = equal.find(x => x.name.toLowerCase() === e.name.toLowerCase()) ?? (e.selector.trim() ? equal[0] : undefined), taken = own.some(x => x.name.toLowerCase() === e.name.toLowerCase());
    const name = same?.name ?? (taken ? freeName(e.name, names) : e.name);
    names.add(name.toLowerCase());
    if (!same) fresh.push({ ...e, id: newId(), name });
    if (name !== e.name) { const mark = '\0' + later.length; later.push([mark, name]); steps = swap(steps, 'element', e.name, mark); }
  }
  for (const [mark, name] of later) steps = swap(steps, 'element', mark, name);
  place(steps, get().sel, fresh);
  return true;
}
function place(steps: Step[], chosen: string[], elements: UiElement[] = [], variables: FlowVar[] = []) {
  const items = steps.map(copyOf), { sub } = get();
  change(d => placed(d, sub, items, chosen, elements, variables));
  set({ sel: items.map(i => i.id) });
  open(items.map(i => i.id));
}
function placed(d: Doc, sub: string, items: Step[], chosen: string[], elements: UiElement[] = [], variables: FlowVar[] = []): Doc {
  const after = chosen.filter(i => find(d.flow.subflows.find(x => x.name === sub)?.steps ?? NONE, i));
  return {
    elements: elements.length ? [...d.elements, ...elements] : d.elements,
    flow: { ...d.flow, variables: variables.length ? [...d.flow.variables, ...variables] : d.flow.variables, subflows: d.flow.subflows.map(x => {
      if (x.name !== sub) return x;
      const at = after.length ? [...withBranches(x.steps, new Set(after), shapeOf)].map(i => find(x.steps, i)!.loc).filter(l => l.parent === find(x.steps, after[0])!.loc.parent) : [];
      const loc = at.length ? { parent: at[0].parent, index: Math.max(...at.map(l => l.index)) + 1 } : { parent: null, index: x.steps.length };
      // Behind a selected case means into it, at its beginning like a new action.
      return { ...x, steps: put(x.steps, loc, items, shapeOf, true) };
    }) },
  };
}

const unknown = (a: AiAnswer, f: Flow) => { const known = new Set(f.variables.map(v => v.name.toLowerCase())); return a.variables.filter(v => !known.has(v.name.toLowerCase())); };
export function insertAnswer(a: AiAnswer) { place(a.steps, get().sel, [], unknown(a, get().doc!.flow)); }
/** The flow as it would be with the proposal, so a further wish can build on it. */
export function withAnswer(a: AiAnswer): Flow {
  const d = get().doc ?? { flow: { format: 1, name: 'x', description: '', variables: [], subflows: [{ name: 'Main', steps: [] }] }, elements: [] };
  return a.edited ?? placed(d, get().doc ? get().sub : 'Main', a.steps.map(copyOf), get().sel, [], unknown(a, d.flow)).flow;
}
/** What a change was made for. The name may change meanwhile, the content may not. */
const prints = new WeakMap<Flow, string>();
export function printOf(f: Flow) { let p = prints.get(f); if (p === undefined) prints.set(f, p = JSON.stringify([f.variables, f.subflows])); return p; }
/** Takes over a changed flow as one step to undo. False when the flow is no longer the one the change was made for. */
export function applyEdit(base: string, next: Flow, sub: string): boolean {
  const { doc } = get();
  if (!doc || printOf(doc.flow) !== base) return false;
  const old = new Map(doc.flow.subflows.flatMap(x => all(x.steps)).map(x => [x.id, x]));
  change(d => ({ ...d, flow: { ...d.flow, variables: next.variables, subflows: next.subflows } }));
  set({ sub: next.subflows.some(x => x.name === sub) ? sub : 'Main' });
  const mine = stepsOf(get()), ids = all(mine).filter(x => { const o = old.get(x.id); return !o || JSON.stringify([o.params, o.outputs, o.disabled, o.onError]) !== JSON.stringify([x.params, x.outputs, x.disabled, x.onError]); }).map(x => x.id);
  set({ sel: ids });
  open(ids);
  return true;
}

// ---- picking and recording: the window steps aside until the user is done
/** sap is the program SAP GUI, fiori is SAP in the browser. */
export type Source = 'desktop' | 'web' | 'sap' | 'fiori';
/** What a recording needs to know: the names in use, and whether the flow has to connect to SAP first. */
const given = (d: Doc) => ({ taken: d.elements.map(e => e.name), attach: !d.flow.subflows.some(x => all(x.steps).some(s => s.action === 'sap.login' || s.action === 'sap.attach')) });
export async function record(kind: Source, url = '') {
  const d = get().doc;
  const r = d && await ask<{ steps: Step[]; elements: UiElement[] } | null>('record', { kind, url, ...given(d) });
  if (!r) return;
  if (!r.steps.length) return toast(t('Es wurde nichts aufgezeichnet.', 'Nothing was recorded.'));
  place(r.steps, get().sel, r.elements);
}
/** Puts a script of SAP's own recorder into the flow as steps. It is only read, never run. */
export async function sapScript() {
  const path = await ask<string | null>('pickPath', { type: 'vbs' }), d = get().doc;
  const r = path && d && await ask<{ steps: Step[]; elements: UiElement[]; lost: number }>('sap.script', { path, ...given(d) });
  if (!r) return;
  if (!r.steps.length) return toast(t('In der Datei steht kein Schritt aus dem SAP-Rekorder.', 'The file has no step from the SAP recorder.'), true);
  place(r.steps, get().sel, r.elements);
  if (r.lost) toast((r.lost === 1 ? t('Eine Zeile des Skripts steht als Kommentar im Flow, weil sie keinem Schritt entspricht.', 'One line of the script is in the flow as a comment because no step matches it.') : t(`${r.lost} Zeilen des Skripts stehen als Kommentar im Flow, weil sie keinem Schritt entsprechen.`, `${r.lost} lines of the script are in the flow as comments because no step matches them.`))
    + (r.steps.some(s => s.disabled) ? t(' Schritte aus Bedingungen, Schleifen und Prozeduren sind deaktiviert.', ' Steps from conditions, loops and procedures are disabled.') : '') + t(' Trag das bitte von Hand nach.', ' Please add this by hand.'));
}
/** Picks an element, stores it with a free name and returns that name. */
export async function pickElement(kind: UiElement['kind'], url = '', replace?: string): Promise<string | undefined> {
  const e = await ask<UiElement | null>('element.pick', { kind, url }), d = get().doc;
  if (!e || !d) return undefined;
  if (replace) { change(x => ({ ...x, elements: x.elements.map(y => (y.id === replace ? { ...y, kind: e.kind, selector: e.selector } : y)) })); return undefined; }
  const same = d.elements.find(x => x.selector === e.selector && x.kind === e.kind);
  if (same) return same.name;
  const base = e.name.replaceAll('%', '').trim() || 'Element', name = freeName(base, new Set(d.elements.map(x => x.name.toLowerCase())));
  change(x => ({ ...x, elements: [...x.elements, { ...e, name }] }));
  return name;
}

// ---- names used in several places
/** taken: in small letters */
function freeName(base: string, taken: Set<string>) {
  let name = base;
  for (let i = 2; taken.has(name.toLowerCase()); i++) name = base + ' ' + i;
  return name;
}
/** Puts another subflow or element wherever the old one is chosen as a parameter. */
function swap(steps: Step[], type: 'subflow' | 'element' | 'flow', from: string, to: string): Step[] {
  const { defs } = get();
  const go = (l: Step[]): Step[] => l.map(s => {
    const hit = (defs[s.action]?.params ?? []).filter(p => p.type === type && (type === 'flow' ? s.params[p.name]?.trim() : s.params[p.name])?.toLowerCase() === from.toLowerCase());
    const err = type === 'subflow' && s.onError?.mode === 'subflow' && s.onError.target?.toLowerCase() === from.toLowerCase();
    if (!hit.length && !err && !s.children) return s;
    return { ...s, params: hit.length ? { ...s.params, ...Object.fromEntries(hit.map(p => [p.name, to])) } : s.params, ...(err && { onError: { ...s.onError!, target: to } }), ...(s.children && { children: go(s.children) }) };
  });
  return go(steps);
}
export const renameUses = (type: 'subflow' | 'element' | 'flow', from: string, to: string, d: Doc): Doc => ({ ...d, flow: { ...d.flow, subflows: d.flow.subflows.map(x => ({ ...x, steps: swap(x.steps, type, from, to) })) } });
export function addSubflow() {
  const names = new Set(get().doc!.flow.subflows.map(x => x.name.toLowerCase()));
  let i = 1;
  while (names.has('subflow' + i)) i++;
  editFlow({ subflows: [...get().doc!.flow.subflows, { name: 'Subflow' + i, steps: [] }] });
  set({ sub: 'Subflow' + i, sel: [] });
}
export function renameSubflow(from: string, to: string) {
  to = to.trim();
  if (!to || to === from || from === 'Main') return;
  if (/^(haupt|main)$/i.test(to)) return toast(t(`„${to}“ ist für den ersten Teil des Flows vergeben. Bitte nimm einen anderen Namen.`, `"${to}" is reserved for the first part of the flow. Please use another name.`), true);
  if (get().doc!.flow.subflows.some(x => x !== undefined && x.name.toLowerCase() === to.toLowerCase() && x.name !== from)) return toast(t(`„${to}“ gibt es schon.`, `"${to}" already exists.`), true);
  change(d => { const r = renameUses('subflow', from, to, d); return { ...r, flow: { ...r.flow, subflows: r.flow.subflows.map(x => (x.name === from ? { ...x, name: to } : x)) } }; });
  set(s => ({ sub: s.sub === from ? to : s.sub }));
}
export function deleteSubflow(name: string) {
  if (name === 'Main') return;
  editFlow({ subflows: get().doc!.flow.subflows.filter(x => x.name !== name) });
  if (get().sub === name) set({ sub: 'Main', sel: [] });
}
export function goTo(sub: string, id?: string) { set({ sub, sel: id ? [id] : [], side: 'step' }); if (id) { open([id]); reveal(id); } }
export const reveal = (id: string) => requestAnimationFrame(() => document.getElementById('s-' + id)?.scrollIntoView({ block: 'nearest' }));

/** What is wrong with the name of an input or output. */
export const nameProblem = (l: FlowVar[], i: number) => !l[i]?.name ? t('Bitte einen Namen eingeben.', 'Please enter a name.') : l.some((v, n) => n !== i && v.name.toLowerCase() === l[i].name.toLowerCase()) ? t('Diesen Namen gibt es schon.', 'This name exists already.') : undefined;
/** All variable names the flow can know, for suggestions. */
export function variableNames(d: Doc): string[] {
  // Upper and lower case make no difference, the first spelling counts.
  const { defs } = get(), r = new Map<string, string>(), add = (n: string) => { if (!r.has(n.toLowerCase())) r.set(n.toLowerCase(), n); };
  d.flow.variables.forEach(v => add(v.name));
  for (const s of d.flow.subflows.flatMap(x => all(x.steps))) {
    const def = defs[s.action];
    def?.outputs.forEach(o => add(s.outputs?.[o.name] || o.name));
    def?.params.filter(p => p.type === 'variable').forEach(p => add((s.params[p.name] ?? '').trim().replace(/^%+|%+$/g, '')));
  }
  r.delete('');
  return [...r.values()].sort((a, b) => a.localeCompare(b));
}

// ---- running
export function toggleBreak(id: string) {
  const breaks = new Set(get().breaks);
  if (!breaks.delete(id)) breaks.add(id);
  set({ breaks });
  localStorage.setItem('breaks:' + get().doc!.flow.name, JSON.stringify([...breaks]));
}
export const start = (o: { step?: boolean; startAt?: string } = {}, name?: string) => once('start', () => begin(o, name));
async function begin(o: { step?: boolean; startAt?: string }, name?: string) {
  if (!(name || get().doc) || get().run) return;
  await commit('.title input');
  if (!(await flush())) return toast(t('Der Flow lässt sich nicht sichern und startet deshalb nicht. ', 'The flow cannot be saved and therefore does not start. ') + trouble, true);
  const { breaks, sub, doc } = get();
  // Only now, because the flow may just have got a new name.
  name ??= doc?.flow.name;
  if (!name) return;
  set({ result: null, times: {}, log: [], vars: {} });
  shown = name;
  await ask('run.start', { name, breakpoints: doc ? [...breaks] : [], ...(o.step && { step: true }), ...(o.startAt && { startAt: o.startAt, subflow: sub }) });
}
export function playPause() {
  const { run } = get();
  if (!run) return start();
  if (run.flow !== get().doc?.flow.name) return;
  return ask(run.state === 'paused' ? 'run.resume' : 'run.pause');
}
export const stepOnce = () => { const { run, doc } = get(); return !run ? start({ step: true }) : run.flow === doc?.flow.name ? ask('run.step') : undefined; };
export const stop = () => get().run && ask('run.stop');

const begun = (at: string): LogLine => ({ kind: 'log', text: t('Gestartet', 'Started'), level: 'info', ms: 0, at });
on('notice', d => toast(d.text, d.bad));
on('run', d => {
  told++;
  const s = get();
  // The run keeps the name it started with, although the flow may have a new one by now.
  if (d.state !== 'started' && s.run) d = { ...d, flow: s.run.flow };
  // Without its start this page knows nothing about a run, so it only tells how it ended.
  const known = d.state === 'started' || !!s.run, here = known && s.doc?.flow.name === d.flow;
  // The log tells the whole story of a run: start, whatever it reports, and how it ended.
  const line = (text: string, level = 'info', step?: string): LogLine => ({ kind: 'log', text, level, step, ms: 0, at: d.at });
  if (d.state === 'started') {
    if (here || !s.doc) shown = d.flow;
    return set({ run: { flow: d.flow, state: 'running' }, ...(shown === d.flow && { result: null, times: {}, vars: {}, log: [begun(d.at)] }) });
  }
  const end = d.ok ? line(t('Fertig in ', 'Finished in ') + secs(d.ms)) : d.cancelled ? line(t('Gestoppt nach ', 'Stopped after ') + secs(d.ms), 'warn') : line(d.error ?? t('Fehlgeschlagen', 'Failed'), 'error', d.errorStep);
  set({ run: null, ...(known && shown === d.flow && { result: d, log: [...s.log, end].slice(-2000) }) });
  if (d.ok || d.cancelled) { if (!here) toast(d.ok ? t(`„${d.flow}“ ist fertig.`, `"${d.flow}" finished.`) : t(`„${d.flow}“ wurde gestoppt.`, `"${d.flow}" was stopped.`)); return; }
  if (!here) return toast(`${d.flow}: ${d.error}`, true);
  const at = d.errorStep && s.doc!.flow.subflows.find(x => find(x.steps, d.errorStep));
  if (at) goTo(at.name, d.errorStep);
});
on('steps', (d: { events: LogLine[]; vars: Record<string, Preview> }) => {
  const s = get(), times = { ...s.times }, log: LogLine[] = [];
  let run = s.run;
  if (!run) return;
  for (const e of d.events) {
    if (e.kind === 'log') log.push(e);
    else if (e.kind === 'stepDone') times[e.step!] = e.ms;
    else if (run && e.kind === 'step') run = { ...run, current: e.step };
    else if (run && e.kind === 'paused') {
      run = { ...run, state: 'paused', current: e.step ?? run.current };
      const at = s.doc?.flow.name === run.flow && s.doc.flow.subflows.find(x => find(x.steps, run!.current!));
      if (at) queueMicrotask(() => { set(x => ({ sub: at.name, sel: x.sub === at.name ? x.sel : [] })); open([run!.current!]); reveal(run!.current!); });
    } else if (run && e.kind === 'resumed') run = { ...run, state: 'running' };
  }
  set(run && run.flow !== shown ? { run } : { run, times, vars: { ...s.vars, ...d.vars }, log: log.length ? [...s.log, ...log].slice(-2000) : s.log });
});
