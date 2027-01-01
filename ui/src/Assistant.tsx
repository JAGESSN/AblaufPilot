import { ArrowUp, ArrowUpDown, BookOpen, CircleHelp, Compass, CornerDownRight, Hammer, LoaderCircle, Minus, Pencil, Plus, ShieldAlert, Sparkles, X } from 'lucide-react';
import { AnimatePresence, motion, useReducedMotion } from 'motion/react';
import { Fragment, useEffect, useMemo, useRef } from 'react';
import { create } from 'zustand';
import { call, on } from './bridge';
import { compare, short, values, type Line } from './diff';
import { Blocks, openHelp } from './Help';
import { isThanks, kindOf, type Kind } from './kind';
import { summary } from './Steps';
import { startTour } from './Tour';
import { tourFor } from './tours';
import { applyEdit, closeFlow, createFlow, insertAnswer, once, printOf, subName, t, toast, tx, useStore, veil, withAnswer } from './store';
import { all } from './tree';
import type { AiAnswer, AiMessage, AiReply, Flow, Hit, Step } from './types';
import { ActionIcon, IconButton } from './ui';

type Entry = { id: number; q: string } & ({ kind: 'ask'; r: AiReply; searched?: boolean; error?: boolean } | { kind: 'build'; a: AiAnswer; used?: boolean; on: Ground });
/** What a proposal was made for: the open flow at that moment, or none. */
interface Ground { flow?: Flow; print: string; sub: string; /** all wishes so far when one builds on the other */ chain?: string[] }
type Phase = { is: 'idle' } | ({ q: string; kind: Kind; error?: About } & ({ is: 'check'; m: AiMessage; on: Ground } | { is: 'busy'; stage?: string }));
interface About { step?: string; error: string }
const ground = (): Ground => { const { doc, sub } = useStore.getState(); return { flow: doc?.flow, print: doc ? printOf(doc.flow) : '', sub: doc ? sub : 'Main' }; };
/** The last proposal while it is still open, so "and also …" can build on it. */
function draft(talk: Entry[], print: string) { const e = talk.findLast(x => x.kind === 'build' && (x.a.steps.length > 0 || !!x.a.edited)); return e?.kind === 'build' && !e.used && e.on.print === print ? e : undefined; }
/** Kept outside the panel, so another page or tab does not lose a running question. */
const useAi = create<{ open: boolean; quick: boolean; wish: string; as?: Kind; alone?: boolean; talk: Entry[]; phase: Phase; about?: About }>(() => ({ open: false, quick: false, wish: '', talk: [], phase: { is: 'idle' } }));
const put = useAi.setState, get = useAi.getState;
let last = 0;
on('ai.stage', (d: { stage: string }) => { const p = get().phase; if (p.is === 'busy') put({ phase: { ...p, stage: d.stage } }); });
const off = () => useStore.getState().settings.ai.provider === 'off';
const add = (e: Omit<Extract<Entry, { kind: 'ask' }>, 'id'> | Omit<Extract<Entry, { kind: 'build' }>, 'id'>) => put(s => ({ talk: [...s.talk.slice(-19), { ...e, id: ++last } as Entry], phase: { is: 'idle' } }));
/** Nothing typed gets lost when a request fails or is cancelled. */
const giveBack = (q: string, about?: About) => put(s => ({ phase: { is: 'idle' }, wish: s.wish || (q === why() ? '' : q), about }));

/** What the user has in front of them, so "this action" means something. */
function where() {
  const s = useStore.getState(), step = s.sel.length === 1 ? all(s.doc?.flow.subflows.flatMap(x => x.steps) ?? []).find(x => x.id === s.sel[0]) : undefined;
  const page = { flows: t('Flows', 'Flows'), triggers: t('Auslöser', 'Triggers'), history: t('Verlauf', 'History'), settings: t('Einstellungen', 'Settings'), designer: 'Designer' }[s.view], def = step && s.defs[step.action];
  return { action: def?.id, where: ['Page: ' + page, def && 'Chosen action: ' + tx(def.name), s.view === 'designer' && s.result?.error && 'Last error: ' + s.result.error].filter(Boolean).join('\n') };
}
async function run(q: string, kind: Kind, error?: About, remark = '') {
  put({ phase: { is: 'busy', q, kind, error }, wish: '', as: undefined, about: undefined });
  const { talk, alone } = get(), d = useStore.getState().doc, on = ground(), open = kind === 'build' && !alone ? draft(talk, on.print) : undefined;
  put({ alone: undefined });
  on.chain = open ? [...(open.on.chain ?? [open.q]), q] : [q];
  const flow = open ? withAnswer(open.a) : d?.flow;
  try {
    if (!error && kind === 'ask' && isThanks(q)) return add({ kind: 'ask', q, searched: true, r: { found: true, text: draft(talk, on.print) ? t('Gern. Der Vorschlag oben ist noch nicht im Flow, das geht mit dem Knopf darunter.', 'You are welcome. The proposal above is not in the flow yet, the button below it does that.') : t('Gern.', 'You are welcome.'), places: [] } });
    // Without a model the same field still finds the right place in the manual.
    if (off()) { const l = await call<Hit[]>('manual.find', { text: error ? error.error : q }); return add({ kind: 'ask', q, searched: true, r: { found: false, text: '', places: l.slice(0, 6) } }); }
    const m = error ? await call<AiMessage>('ai.explain', { flow: d?.flow, wish: remark, ...error })
      : kind === 'build' ? await call<AiMessage>('ai.prepare', { wish: q + failure(q, flow), flow, elements: d?.elements, sub: on.sub, sel: useStore.getState().sel })
      : await call<AiMessage>('ai.question', { text: q, ...where(), past: talk.flatMap(e => (e.kind === 'ask' && e.r.found && !e.searched ? [{ question: e.q, answer: e.r.text }] : [])).slice(-3) });
    // What leaves this computer is shown first, word for word.
    if (m.external) put({ phase: { is: 'check', q, kind, error, m, on } }); else await send(m, q, kind, on, error);
  } catch (e) { giveBack(q, error); toast((e as Error).message, true); }
}
/** "Fix the error" needs to know which one. */
function failure(q: string, flow?: Flow) {
  const { result: r, sub } = useStore.getState();
  if (!r?.error || !flow || !/fehler|behebe|repar|korrigier|geht nicht|klappt nicht|\b(fix|error|repair|fail\w*|doesn.t work)\b/i.test(q)) return '';
  const nr = all(flow.subflows.find(x => x.name === sub)?.steps ?? []).findIndex(x => x.id === r.errorStep) + 1;
  return '\nThe last run failed' + (nr ? ' at step ' + nr : '') + ': ' + r.error;
}
async function send(m: AiMessage, q: string, kind: Kind, on: Ground, error?: About) {
  put({ phase: { is: 'busy', q, kind, error } });
  try {
    const r = await call<AiAnswer | AiReply | null>('ai.send', { id: m.id });
    if (!r) giveBack(q, error); else if ('found' in r) add({ kind: 'ask', q, r, error: !!error }); else add({ kind: 'build', q, a: r, on });
  } catch (e) { giveBack(q, error); toast((e as Error).message, true); }
}
const why = () => t('Warum ist das fehlgeschlagen?', 'Why did this fail?');
export function explain(error: string, step?: string) {
  useStore.setState({ side: 'ai' });
  if (get().phase.is === 'idle') void run(why(), 'ask', { error, step }); else put({ about: { error, step } });
}
/** In the designer the assistant is a tab, everywhere else a panel at the same edge. */
export function openAssistant(quick = false) {
  if (useStore.getState().view === 'designer') useStore.setState({ side: 'ai' }); else put({ open: true, quick });
  requestAnimationFrame(() => document.getElementById('ask')?.focus());
}
export const closeAssistant = () => put({ open: false, quick: false });
let before = useStore.getState().side;
useStore.subscribe((s, old) => { if (s.side === 'ai' && old.side !== 'ai') before = old.side; });
export function assistantKey() {
  const { view, side } = useStore.getState();
  if (view === 'designer' ? side !== 'ai' : !get().open) return openAssistant(true);
  if (view !== 'designer') return put({ open: false, quick: true });
  useStore.setState({ side: before });
  requestAnimationFrame(() => document.getElementById('steps')?.focus());
}

/** The number a step will have, so the next wish can name it. */
const numbers = (l: Step[]) => new Map(all(l).map((s, i) => [s.id, i + 1]));
const Nr = ({ n }: { n?: number }) => <em className="nr">{n}</em>;
function Tree({ l, d = 0, nr = numbers(l) }: { l: Step[]; d?: number; nr?: Map<string, number> }) {
  const defs = useStore(s => s.defs);
  return <>{l.map(s => { const a = defs[s.action]; return <div key={s.id}><div className="offer" style={{ paddingLeft: d * 14 }}><Nr n={nr.get(s.id)} /><ActionIcon def={a} small /><span><b>{a ? tx(a.name) : s.action}</b>{a && <small className="sum">{summary(s, a)}</small>}</span>{a?.risky && <ShieldAlert className="bad" aria-label={t('Löscht oder beendet etwas', 'Deletes or ends something')} />}</div>{s.children && <Tree l={s.children} d={d + 1} nr={nr} />}</div>; })}</>;
}

const SIGN = { new: Plus, changed: Pencil, moved: ArrowUpDown, gone: Minus, same: null };
/** One changed step: the sign says what happens, the lines below which values are different. */
function Row({ l, n }: { l: Line; n?: number }) {
  const a = useStore(s => s.defs[l.step.action]), Sign = SIGN[l.is], w = l.before, s = l.step;
  const word = { new: t('Neu', 'New'), changed: t('Geändert', 'Changed'), moved: t('Verschoben', 'Moved'), gone: t('Entfällt', 'Removed'), same: '' }[l.is];
  const show = (name: string, given?: string) => { const p = a?.params.find(x => x.name === name), v = given ?? p?.default, o = p?.options?.find(x => x.value === v); return v && veil(name, v) !== v ? '•••' : o ? t(o.de, o.en) : p?.type === 'bool' && v ? (v === 'true' ? t('Ja', 'Yes') : t('Nein', 'No')) : v || t('leer', 'empty'); };
  const more = l.is !== 'changed' || !w ? [] : [!!w.disabled !== !!s.disabled && (s.disabled ? t('Ausgeschaltet', 'Turned off') : t('Eingeschaltet', 'Turned on')), JSON.stringify(w.onError) !== JSON.stringify(s.onError) && t('Verhalten bei Fehlern geändert', 'Error handling changed'), JSON.stringify(w.outputs ?? {}) !== JSON.stringify(s.outputs ?? {}) && t('Ergebnis heißt jetzt ', 'Result is now called ') + Object.values(s.outputs ?? {}).join(', ')].filter(Boolean);
  return <div className={'offer line ' + l.is} style={{ paddingLeft: l.depth * 14 }}><i title={word}>{Sign && <Sign aria-label={word} />}</i><Nr n={n} /><ActionIcon def={a} small /><span><b>{a ? tx(a.name) : s.action}</b>
    {l.is === 'changed' && w ? <>{values(w, s).map(v => <small key={v.name} className="swap">{tx(a?.params.find(p => p.name === v.name)?.label ?? { de: v.name, en: v.name })}: <del>{show(v.name, v.from)}</del> → <ins>{show(v.name, v.to)}</ins></small>)}{more.map(m => <small key={String(m)}>{m}</small>)}</> : a && <small className="sum">{summary(s, a)}</small>}</span>
    {a?.risky && l.is !== 'gone' && l.is !== 'same' && <ShieldAlert className="bad" aria-label={t('Löscht oder beendet etwas', 'Deletes or ends something')} />}</div>;
}
function Changes({ from, to }: { from?: Flow; to: Flow }) {
  const parts = useMemo(() => to.subflows.map(x => ({ name: x.name, nr: numbers(x.steps), l: compare(from?.subflows.find(y => y.name === x.name)?.steps ?? [], x.steps) })).filter(x => x.l.some(y => y.is !== 'same')), [from, to]);
  const vars = to.variables.filter(v => JSON.stringify(from?.variables.find(x => x.name === v.name)) !== JSON.stringify(v)).map(v => v.name), lost = (from?.variables ?? []).filter(v => !to.variables.some(x => x.name === v.name)).map(v => v.name);
  return <div className="offers">{parts.map(p => <Fragment key={p.name}>{to.subflows.length > 1 && <h4>{subName(p.name)}</h4>}{short(p.l).map((x, i) => (typeof x === 'number' ? <p className="skip" key={i}>{x === 1 ? t('1 Schritt bleibt gleich', '1 step stays the same') : x + t(' Schritte bleiben gleich', ' steps stay the same')}</p> : <Row key={x.step.id + x.is} l={x} n={x.is === 'gone' ? undefined : p.nr.get(x.step.id)} />))}</Fragment>)}
    {vars.length > 0 && <p className="skip">{t('Variablen neu oder geändert: ', 'Variables new or changed: ') + vars.join(', ')}</p>}{lost.length > 0 && <p className="skip">{t('Variablen entfallen: ', 'Variables removed: ') + lost.join(', ')}</p>}</div>;
}
/** The conversation goes on in the designer, where the assistant is a tab. */
async function intoNew() { await createFlow(); if (useStore.getState().doc) useStore.setState({ side: 'ai' }); }
const markUsed = (id: number) => put(s => ({ talk: s.talk.map(x => (x.id === id ? { ...x, used: true } as Entry : x)) }));
const takeOver = (e: Extract<Entry, { kind: 'build' }>, next: Flow) => once('insert', () => replace(e, next));
async function replace(e: Extract<Entry, { kind: 'build' }>, next: Flow) {
  let base = e.on.print;
  if (!e.on.flow) { await intoNew(); const d = useStore.getState().doc; if (!d) return; base = printOf(d.flow); }
  if (applyEdit(base, next, e.on.sub)) markUsed(e.id); else toast(t('Der Flow wurde inzwischen geändert. Frag bitte noch einmal.', 'The flow has changed in the meantime. Please ask again.'), true);
}

const plain = (_: string, x: React.ReactNode, k: number) => <Fragment key={k}>{x}</Fragment>;
function Places({ l }: { l: Hit[] }) {
  return <div className="places">{l.map(h => <button key={h.chapter + h.slug} type="button" onClick={() => void openHelp(h.chapter + '#' + h.slug)}><BookOpen /><span>{h.title}{h.title !== h.in && <small>{h.in}</small>}</span></button>)}</div>;
}
/** Tours are prepared. Which one fits is decided here, not by the model. */
function Show({ e }: { e: Extract<Entry, { kind: 'ask' }> }) {
  const x = tourFor(e.q, e.r.places);
  return x ? <button type="button" className="second show" onClick={() => startTour(x.id)}><Compass />{t('Zeig es mir: ', 'Show me: ') + t(x.de, x.en)}</button> : null;
}
function Reply({ e, newest }: { e: Entry; newest: boolean }) {
  const doc = useStore(s => !!s.doc), print = useStore(s => (s.doc ? printOf(s.doc.flow) : '')), live = useStore(s => !!s.run && s.run.flow === s.doc?.flow.name);
  const other = (k: Kind, text: string) => newest && !off() && <button type="button" className="link other" onClick={() => void run(e.q, k)}>{text}</button>;
  if (e.kind === 'ask') return <div className="reply">
    {e.r.found ? <div className="said"><Blocks text={e.r.text} link={plain} /></div> : <p>{e.searched ? (e.r.places.length ? t('Das steht dazu im Handbuch:', 'This is in the manual:') : t('Dazu steht nichts im Handbuch.', 'The manual has nothing on that.')) : t('Darauf gibt das Handbuch keine Antwort.', 'The manual has no answer to that.') + (e.r.places.length ? t(' Am nächsten kommt:', ' This comes closest:') : '')}</p>}
    <Places l={e.r.places} />{!e.error && <Show e={e} />}{!e.error && !e.searched && other('build', t('Lieber den Flow bauen oder ändern', 'Build or change the flow instead'))}</div>;
  const { edited } = e.a, fits = e.on.print === print;
  return <div className="reply">
    <p className="answer">{e.a.text}</p>
    {edited && <><Changes from={e.on.flow} to={edited} />
      {e.a.risky && <p className="err box">{t('Der geänderte Flow löscht oder beendet etwas. Bitte vor dem Start genau ansehen.', 'The changed flow deletes or ends something. Please check it before running.')}</p>}
      {e.a.notes.length > 0 && <p className="note"><b>{t('Das musst du noch richten:', 'You still have to fix this:')}</b></p>}
      {e.a.notes.map((n, i) => <p className="note" key={i}>{n}</p>)}
      {fits ? <button type="button" className="primary" disabled={live} onClick={() => void takeOver(e, edited)}>{e.on.flow ? t('Übernehmen', 'Apply') : t('In neuen Flow einfügen', 'Insert into a new flow')}</button>
        : !e.used && newest && <button type="button" className="second" onClick={() => void run((e.on.chain ?? [e.q]).join('\n'), 'build')}>{t('Noch einmal fragen', 'Ask again')}</button>}
      <p className="hint">{fits ? (live ? t('Der Flow läuft gerade. Übernehmen geht danach.', 'The flow is running. You can apply this afterwards.') : t('Es läuft nichts von allein. Strg+Z nimmt die Änderung zurück.', 'Nothing runs by itself. Ctrl+Z takes the change back.')) : e.used ? t('Übernommen. Strg+Z nimmt die Änderung zurück.', 'Applied. Ctrl+Z takes the change back.') : t('Der Flow sieht inzwischen anders aus, deshalb passt der Vorschlag nicht mehr.', 'The flow looks different by now, so the proposal no longer fits.')}</p></>}
    {!edited && e.a.steps.length > 0 && <><div className="offers"><Tree l={e.a.steps} /></div>
      {e.a.risky && <p className="err box">{t('Der Vorschlag löscht oder beendet etwas. Bitte vor dem Start genau ansehen.', 'The proposal deletes or ends something. Please check it before running.')}</p>}
      {e.a.notes.length > 0 && <p className="note"><b>{t('Das musst du noch richten:', 'You still have to fix this:')}</b></p>}
      {e.a.notes.map((n, i) => <p className="note" key={i}>{n}</p>)}
      <button type="button" className={e.used ? 'second' : 'primary'} onClick={() => void once('insert', async () => { if (!useStore.getState().doc) await intoNew(); if (!useStore.getState().doc) return; insertAnswer(e.a); markUsed(e.id); })}>{!doc ? t('In neuen Flow einfügen', 'Insert into a new flow') : e.used ? t('Noch einmal einfügen', 'Insert again') : t('Einfügen', 'Insert')}</button>
      <p className="hint">{t('Es läuft nichts von allein. Strg+Z nimmt das Einfügen zurück.', 'Nothing runs by itself. Ctrl+Z takes the insertion back.')}</p></>}
    {other('ask', t('Lieber als Frage beantworten', 'Answer it as a question instead'))}</div>;
}

export function Assistant() {
  const { wish, as, alone, phase, about, talk } = useAi(), has = useStore(s => !!s.doc?.flow.subflows.some(x => x.steps.length)), print = useStore(s => (s.doc ? printOf(s.doc.flow) : '')), none = useStore(s => s.settings.ai.provider === 'off'), view = useStore(s => s.view), failed = useStore(s => !!s.result?.error);
  const box = useRef<HTMLTextAreaElement>(null), list = useRef<HTMLDivElement>(null), kind = as ?? kindOf(wish), busy = phase.is !== 'idle', open = !none && !alone && !about ? draft(talk, print) : undefined;
  useEffect(() => { box.current?.focus(); }, []);
  useEffect(() => { const x = box.current; if (x) { x.style.height = 'auto'; x.style.height = Math.min(220, x.scrollHeight) + 'px'; } }, [wish]);
  // The newest question goes to the top, so a long answer is read from its beginning.
  useEffect(() => { const l = list.current, q = l?.querySelector<HTMLElement>('.turn:last-of-type'); if (l && q) l.scrollTop = q.offsetTop - l.offsetTop - 6; }, [talk.length, phase.is]);
  const ideas = view === 'triggers' ? [t('Wie lege ich einen Zeitplan an?', 'How do I create a schedule?'), t('Warum hat mein Auslöser nicht ausgelöst?', 'Why did my trigger not fire?')]
    : view === 'designer' ? [t('Was ist eine Variable?', 'What is a variable?'), t('Wie nehme ich auf, was ich tue?', 'How do I record what I do?'), ...(failed && !none ? [] : [t('Wie suche ich einen Fehler?', 'How do I find an error?')])]
    : view === 'settings' ? [t('Welches Modell passt zu meinem PC?', 'Which model fits my PC?'), t('Was verlässt meinen PC?', 'What leaves my PC?')]
    : [t('Wie baue ich meinen ersten Flow?', 'How do I build my first flow?'), t('Wie drucke ich das Handbuch?', 'How do I print the manual?'), t('Was kann AblaufPilot noch nicht?', 'What can AblaufPilot not do yet?')];
  const go = () => { const q = wish.trim(); if (busy || (!q && !about)) return; if (about) void run(q || why(), 'ask', about, q); else void run(q, none ? 'ask' : kind); };
  return <div className="assistant">
    <div className="scroll talk" ref={list} role="log" aria-label={t('Gespräch', 'Conversation')}>
      {!talk.length && !busy && <div className="quiet">{none ? <BookOpen /> : <Sparkles />}<h3>{none ? t('Frag das Handbuch', 'Ask the manual') : has ? t('Fragen oder ändern lassen', 'Ask, or have it changed') : t('Fragen oder bauen lassen', 'Ask, or have it built')}</h3>
        <p>{none ? t('Du bekommst die passenden Stellen. Mit eingeschalteter KI gibt es fertige Antworten und Flows.', 'You get the matching places. With the AI turned on there are ready answers and flows.') : has ? t('Stell eine Frage oder schreib, was an diesem Flow anders werden soll, etwa „Warte nach Schritt 2 fünf Sekunden“. Du siehst jede Änderung, bevor sie gilt.', 'Ask a question, or write what should be different in this flow, like "Wait five seconds after step 2". You see every change before it counts.') : t('Stell eine Frage zum Programm oder beschreib, was erledigt werden soll.', 'Ask about the program, or describe what should get done.')}</p>
        <div className="ideas">{ideas.map(x => <button key={x} type="button" onClick={() => void run(x, 'ask')}>{x}</button>)}</div>
        {none && <button type="button" className="link" onClick={() => void closeFlow('settings')}>{t('KI einschalten', 'Turn on the AI')}</button>}</div>}
      {talk.map((e, i) => <div className="turn" key={e.id}><p className="mine">{e.q}</p><Reply e={e} newest={i === talk.length - 1 && !busy} /></div>)}
      {phase.is !== 'idle' && <div className="turn"><p className="mine">{phase.q}</p>
        {phase.is === 'check' ? <section className="reply"><h4>{t('Das geht an ', 'This goes to ')}{phase.m.target}</h4><pre className="sent">{phase.m.user}</pre><details><summary>{t('Anleitung für das Modell (immer gleich)', 'Instructions for the model (always the same)')}</summary><pre className="sent">{phase.m.system}</pre></details>
          {phase.kind === 'build' && <p className="note">{t('Findet AblaufPilot Fehler im Vorschlag, gehen danach höchstens zwei weitere Anfragen dorthin. Sie enthalten nur den Vorschlag und die Fehler.', 'If AblaufPilot finds mistakes in the proposal, up to two more requests follow. They only hold the proposal and the mistakes.')}</p>}
          <div className="pair"><button type="button" className="second" onClick={() => giveBack(phase.q, phase.error)}>{t('Zurück', 'Back')}</button><button type="button" className="primary" autoFocus onClick={() => void send(phase.m, phase.q, phase.kind, phase.on, phase.error)}>{t('Senden', 'Send')}</button></div></section>
        : <p className="busy" role="status"><LoaderCircle />{phase.error ? t('Sucht die Ursache …', 'Looking for the cause…') : phase.kind === 'ask' ? t('Liest im Handbuch …', 'Reading the manual…') : phase.stage === 'plan' ? t('Zerlegt die Aufgabe …', 'Splitting the task…') : phase.stage === 'build' ? t('Baut den Vorschlag …', 'Building the proposal…') : phase.stage === 'repair' ? t('Prüft und verbessert …', 'Checking and improving…') : t('Denkt nach …', 'Thinking…')}<button type="button" className="link" onClick={() => void call('ai.cancel')}>{t('Abbrechen', 'Cancel')}</button></p>}</div>}
    </div>
    <form className="composer" onSubmit={e => { e.preventDefault(); go(); }}>
      {about && <div className="err box about"><span>{about.error}</span><IconButton icon={X} label={t('Fehler nicht mehr mitgeben', 'Leave out this error')} onClick={() => put({ about: undefined })} /></div>}
      {open && !!wish.trim() && kind === 'build' && !busy && <div className="onto"><CornerDownRight /><span>{t('Baut auf dem Vorschlag oben auf', 'Builds on the proposal above')}</span><IconButton icon={X} label={t('Vorschlag nicht beachten', 'Ignore the proposal')} onClick={() => { put({ alone: true }); box.current?.focus(); }} /></div>}
      <div className="ask" data-tour="ask"><textarea id="ask" ref={box} rows={2} value={wish} placeholder={about ? t('Was sollte passieren? (freiwillig)', 'What should have happened? (optional)') : none ? t('Frage zum Programm', 'Question about the program') : t('Frage oder Aufgabe', 'Question or task')} aria-label={t('Frage oder Aufgabe', 'Question or task')} onChange={e => put({ wish: e.target.value, ...(!e.target.value && { as: undefined, alone: undefined }) })}
        onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) { e.preventDefault(); go(); } }} />
        {!none && !about && !!wish.trim() && <button type="button" className="kind" title={t('Umschalten', 'Switch')} aria-label={(kind === 'ask' ? t('Wird als Frage beantwortet.', 'Will be answered as a question.') : has ? t('Ändert den Flow.', 'Changes the flow.') : t('Wird als Flow gebaut.', 'Will be built as a flow.')) + ' ' + t('Umschalten', 'Switch')} onClick={() => { put({ as: kind === 'ask' ? 'build' : 'ask' }); box.current?.focus(); }}>{kind === 'ask' ? <CircleHelp /> : <Hammer />}{kind === 'ask' ? t('Frage', 'Question') : has || open ? t('Flow ändern', 'Change flow') : t('Flow bauen', 'Build a flow')}</button>}
        <button className="send" disabled={busy || (!wish.trim() && !about)} aria-label={t('Senden', 'Send')} title={t('Senden', 'Send')}><ArrowUp /></button></div>
    </form>
  </div>;
}
/** Outside the designer. It takes its own column, so nothing of the page is covered. */
export function AssistantPanel() {
  const { open, quick } = useAi(), calm = useReducedMotion(), soft = { type: 'spring', bounce: 0, duration: 0.3 } as const;
  // A closing panel keeps its old props, only variants hear that a key closed it.
  const ways = { away: (now: boolean) => (now ? { opacity: 0, transition: { duration: 0 } } : { opacity: 0, ...(!calm && { x: 40, filter: 'blur(6px)' }), transition: soft }), here: (now: boolean) => ({ opacity: 1, x: 0, filter: 'blur(0px)', transition: now ? { duration: 0 } : soft }) };
  return <AnimatePresence custom={quick}>{open && <motion.aside key="ai" className="asker" aria-label={t('Assistent', 'Assistant')} custom={quick} variants={ways} initial="away" animate="here" exit="away" onKeyDown={e => { if (e.key === 'Escape') { e.stopPropagation(); put({ open: false, quick: true }); } }}>
    <header><h3>{t('Assistent', 'Assistant')}</h3><IconButton icon={X} label={t('Assistent schließen', 'Close assistant')} keys={t('Strg+I', 'Ctrl+I')} onClick={() => put({ open: false, quick: false })} /></header><Assistant /></motion.aside>}</AnimatePresence>;
}
