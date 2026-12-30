import { ArrowUp, BookOpen, CircleHelp, Compass, Hammer, LoaderCircle, ShieldAlert, Sparkles, X } from 'lucide-react';
import { AnimatePresence, motion, useReducedMotion } from 'motion/react';
import { Fragment, useEffect, useRef } from 'react';
import { create } from 'zustand';
import { call, on } from './bridge';
import { Blocks, openHelp } from './Help';
import { kindOf, type Kind } from './kind';
import { summary } from './Steps';
import { startTour } from './Tour';
import { tourFor } from './tours';
import { closeFlow, createFlow, insertAnswer, t, toast, tx, useStore } from './store';
import { all } from './tree';
import type { AiAnswer, AiMessage, AiReply, Hit, Step } from './types';
import { ActionIcon, IconButton } from './ui';

type Entry = { id: number; q: string } & ({ kind: 'ask'; r: AiReply; searched?: boolean; error?: boolean } | { kind: 'build'; a: AiAnswer; used?: boolean });
type Phase = { is: 'idle' } | ({ q: string; kind: Kind; error?: About } & ({ is: 'check'; m: AiMessage } | { is: 'busy'; stage?: string }));
interface About { step?: string; error: string }
/** Kept outside the panel, so another page or tab does not lose a running question. */
const useAi = create<{ open: boolean; quick: boolean; wish: string; as?: Kind; talk: Entry[]; phase: Phase; about?: About }>(() => ({ open: false, quick: false, wish: '', talk: [], phase: { is: 'idle' } }));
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
  const { talk } = get(), d = useStore.getState().doc;
  try {
    // Without a model the same field still finds the right place in the manual.
    if (off()) { const l = await call<Hit[]>('manual.find', { text: error ? error.error : q }); return add({ kind: 'ask', q, searched: true, r: { found: false, text: '', places: l.slice(0, 6) } }); }
    const m = error ? await call<AiMessage>('ai.explain', { flow: d?.flow, wish: remark, ...error })
      : kind === 'build' ? await call<AiMessage>('ai.prepare', { wish: q, flow: d?.flow, elements: d?.elements })
      : await call<AiMessage>('ai.question', { text: q, ...where(), past: talk.flatMap(e => (e.kind === 'ask' && e.r.found ? [{ question: e.q, answer: e.r.text }] : [])).slice(-3) });
    // What leaves this computer is shown first, word for word.
    if (m.external) put({ phase: { is: 'check', q, kind, error, m } }); else await send(m, q, kind, error);
  } catch (e) { giveBack(q, error); toast((e as Error).message, true); }
}
async function send(m: AiMessage, q: string, kind: Kind, error?: About) {
  put({ phase: { is: 'busy', q, kind, error } });
  try {
    const r = await call<AiAnswer | AiReply | null>('ai.send', { id: m.id });
    if (!r) giveBack(q, error); else if ('found' in r) add({ kind: 'ask', q, r, error: !!error }); else add({ kind: 'build', q, a: r });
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
export function assistantKey() { if (useStore.getState().view !== 'designer' && get().open) put({ open: false, quick: true }); else openAssistant(true); }

function Tree({ l, d = 0 }: { l: Step[]; d?: number }) {
  const defs = useStore(s => s.defs);
  return <>{l.map(s => { const a = defs[s.action]; return <div key={s.id}><div className="offer" style={{ paddingLeft: d * 14 }}><ActionIcon def={a} small /><span><b>{a ? tx(a.name) : s.action}</b>{a && <small className="sum">{summary(s, a)}</small>}</span>{a?.risky && <ShieldAlert className="bad" aria-label={t('Löscht oder beendet etwas', 'Deletes or ends something')} />}</div>{s.children && <Tree l={s.children} d={d + 1} />}</div>; })}</>;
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
  const doc = useStore(s => !!s.doc);
  const other = (k: Kind, text: string) => newest && !off() && <button type="button" className="link other" onClick={() => void run(e.q, k)}>{text}</button>;
  if (e.kind === 'ask') return <div className="reply">
    {e.r.found ? <div className="said"><Blocks text={e.r.text} link={plain} /></div> : <p>{e.searched ? (e.r.places.length ? t('Das steht dazu im Handbuch:', 'This is in the manual:') : t('Dazu steht nichts im Handbuch.', 'The manual has nothing on that.')) : t('Darauf gibt das Handbuch keine Antwort.', 'The manual has no answer to that.') + (e.r.places.length ? t(' Am nächsten kommt:', ' This comes closest:') : '')}</p>}
    <Places l={e.r.places} />{!e.error && <Show e={e} />}{!e.error && !e.searched && other('build', t('Lieber einen Flow daraus bauen', 'Build a flow from it instead'))}</div>;
  return <div className="reply">
    <p className="answer">{e.a.text}</p>
    {e.a.steps.length > 0 && <><div className="offers"><Tree l={e.a.steps} /></div>
      {e.a.risky && <p className="err box">{t('Der Vorschlag löscht oder beendet etwas. Bitte vor dem Start genau ansehen.', 'The proposal deletes or ends something. Please check it before running.')}</p>}
      {e.a.notes.length > 0 && <p className="note"><b>{t('Das musst du noch richten:', 'You still have to fix this:')}</b></p>}
      {e.a.notes.map((n, i) => <p className="note" key={i}>{n}</p>)}
      <button type="button" className={e.used ? 'second' : 'primary'} onClick={async () => { if (!useStore.getState().doc) await createFlow(); if (!useStore.getState().doc) return; insertAnswer(e.a); put(s => ({ talk: s.talk.map(x => (x.id === e.id ? { ...x, used: true } as Entry : x)) })); }}>{!doc ? t('In neuen Flow einfügen', 'Insert into a new flow') : e.used ? t('Noch einmal einfügen', 'Insert again') : t('Einfügen', 'Insert')}</button>
      <p className="hint">{t('Es läuft nichts von allein. Strg+Z nimmt das Einfügen zurück.', 'Nothing runs by itself. Ctrl+Z takes the insertion back.')}</p></>}
    {other('ask', t('Lieber als Frage beantworten', 'Answer it as a question instead'))}</div>;
}

export function Assistant() {
  const { wish, as, phase, about, talk } = useAi(), none = useStore(s => s.settings.ai.provider === 'off'), view = useStore(s => s.view), failed = useStore(s => !!s.result?.error);
  const box = useRef<HTMLTextAreaElement>(null), list = useRef<HTMLDivElement>(null), kind = as ?? kindOf(wish), busy = phase.is !== 'idle';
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
      {!talk.length && !busy && <div className="quiet">{none ? <BookOpen /> : <Sparkles />}<h3>{none ? t('Frag das Handbuch', 'Ask the manual') : t('Fragen oder bauen lassen', 'Ask, or have it built')}</h3>
        <p>{none ? t('Du bekommst die passenden Stellen. Mit eingeschalteter KI gibt es fertige Antworten und Flows.', 'You get the matching places. With the AI turned on there are ready answers and flows.') : t('Stell eine Frage zum Programm oder beschreib, was erledigt werden soll.', 'Ask about the program, or describe what should get done.')}</p>
        <div className="ideas">{ideas.map(x => <button key={x} type="button" onClick={() => void run(x, 'ask')}>{x}</button>)}</div>
        {none && <button type="button" className="link" onClick={() => void closeFlow().then(() => useStore.setState({ view: 'settings' }))}>{t('KI einschalten', 'Turn on the AI')}</button>}</div>}
      {talk.map((e, i) => <div className="turn" key={e.id}><p className="mine">{e.q}</p><Reply e={e} newest={i === talk.length - 1 && !busy} /></div>)}
      {phase.is !== 'idle' && <div className="turn"><p className="mine">{phase.q}</p>
        {phase.is === 'check' ? <section className="reply"><h4>{t('Das geht an ', 'This goes to ')}{phase.m.target}</h4><pre className="sent">{phase.m.user}</pre><details><summary>{t('Anleitung für das Modell (immer gleich)', 'Instructions for the model (always the same)')}</summary><pre className="sent">{phase.m.system}</pre></details>
          {phase.kind === 'build' && <p className="note">{t('Findet AblaufPilot Fehler im Vorschlag, gehen danach höchstens zwei weitere Anfragen dorthin. Sie enthalten nur den Vorschlag und die Fehler.', 'If AblaufPilot finds mistakes in the proposal, up to two more requests follow. They only hold the proposal and the mistakes.')}</p>}
          <div className="pair"><button type="button" className="second" onClick={() => giveBack(phase.q, phase.error)}>{t('Zurück', 'Back')}</button><button type="button" className="primary" autoFocus onClick={() => void send(phase.m, phase.q, phase.kind, phase.error)}>{t('Senden', 'Send')}</button></div></section>
        : <p className="busy" role="status"><LoaderCircle />{phase.error ? t('Sucht die Ursache …', 'Looking for the cause…') : phase.kind === 'ask' ? t('Liest im Handbuch …', 'Reading the manual…') : phase.stage === 'plan' ? t('Zerlegt die Aufgabe …', 'Splitting the task…') : phase.stage === 'build' ? t('Baut den Vorschlag …', 'Building the proposal…') : phase.stage === 'repair' ? t('Prüft und verbessert …', 'Checking and improving…') : t('Denkt nach …', 'Thinking…')}<button type="button" className="link" onClick={() => void call('ai.cancel')}>{t('Abbrechen', 'Cancel')}</button></p>}</div>}
    </div>
    <form className="composer" onSubmit={e => { e.preventDefault(); go(); }}>
      {about && <div className="err box about"><span>{about.error}</span><IconButton icon={X} label={t('Fehler nicht mehr mitgeben', 'Leave out this error')} onClick={() => put({ about: undefined })} /></div>}
      <div className="ask" data-tour="ask"><textarea id="ask" ref={box} rows={2} value={wish} placeholder={about ? t('Was sollte passieren? (freiwillig)', 'What should have happened? (optional)') : none ? t('Frage zum Programm', 'Question about the program') : t('Frage oder Aufgabe', 'Question or task')} aria-label={t('Frage oder Aufgabe', 'Question or task')} onChange={e => put({ wish: e.target.value, ...(!e.target.value && { as: undefined }) })}
        onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) { e.preventDefault(); go(); } }} />
        {!none && !about && !!wish.trim() && <button type="button" className="kind" title={t('Umschalten', 'Switch')} aria-label={(kind === 'ask' ? t('Wird als Frage beantwortet.', 'Will be answered as a question.') : t('Wird als Flow gebaut.', 'Will be built as a flow.')) + ' ' + t('Umschalten', 'Switch')} onClick={() => { put({ as: kind === 'ask' ? 'build' : 'ask' }); box.current?.focus(); }}>{kind === 'ask' ? <CircleHelp /> : <Hammer />}{kind === 'ask' ? t('Frage', 'Question') : t('Flow bauen', 'Build a flow')}</button>}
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
