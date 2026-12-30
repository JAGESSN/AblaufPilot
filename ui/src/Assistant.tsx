import { ArrowUp, LoaderCircle, ShieldAlert, Sparkles, X } from 'lucide-react';
import { summary } from './Steps';
import { useEffect, useRef } from 'react';
import { create } from 'zustand';
import { call, on } from './bridge';
import { closeFlow, insertAnswer, t, toast, tx, useStore } from './store';
import type { AiAnswer, AiMessage, Step } from './types';
import { ActionIcon, IconButton } from './ui';

type Phase = { is: 'idle' } | { is: 'check'; m: AiMessage } | { is: 'busy'; stage?: string } | { is: 'done'; a: AiAnswer };
/** Kept outside the panel, so switching tabs does not lose a running question. */
const useAi = create<{ wish: string; phase: Phase; about?: { step?: string; error: string } }>(() => ({ wish: '', phase: { is: 'idle' } }));
const put = useAi.setState;
on('ai.stage', (d: { stage: string }) => useAi.getState().phase.is === 'busy' && put({ phase: { is: 'busy', stage: d.stage } }));

async function prepare() {
  const { wish, about } = useAi.getState(), d = useStore.getState().doc;
  try {
    const m = await call<AiMessage>('ai.prepare', { kind: about ? 'error' : 'flow', wish, flow: d?.flow, elements: d?.elements, step: about?.step, error: about?.error });
    // What leaves this computer is shown first, word for word.
    if (m.external) put({ phase: { is: 'check', m } }); else await send(m);
  } catch (e) { put({ phase: { is: 'idle' } }); toast((e as Error).message, true); }
}
async function send(m: AiMessage) {
  put({ phase: { is: 'busy' } });
  try { const a = await call<AiAnswer | null>('ai.send', { id: m.id }); put({ phase: a ? { is: 'done', a } : { is: 'idle' } }); }
  catch (e) { put({ phase: { is: 'idle' } }); toast((e as Error).message, true); }
}
export function explain(error: string, step?: string) { useStore.setState({ side: 'ai' }); put({ about: { error, step }, phase: { is: 'idle' }, wish: '' }); if (useStore.getState().settings.ai.provider !== 'off') void prepare(); }

function Tree({ l, d = 0 }: { l: Step[]; d?: number }) {
  const defs = useStore(s => s.defs);
  return <>{l.map(s => { const a = defs[s.action]; return <div key={s.id}><div className="offer" style={{ paddingLeft: d * 14 }}><ActionIcon def={a} small /><span><b>{a ? tx(a.name) : s.action}</b>{a && <small className="sum">{summary(s, a)}</small>}</span>{a?.risky && <ShieldAlert className="bad" aria-label={t('Löscht oder beendet etwas', 'Deletes or ends something')} />}</div>{s.children && <Tree l={s.children} d={d + 1} />}</div>; })}</>;
}

export function Assistant() {
  const { wish, phase, about } = useAi(), off = useStore(s => s.settings.ai.provider === 'off'), box = useRef<HTMLTextAreaElement>(null);
  useEffect(() => { box.current?.focus(); }, []);
  useEffect(() => { const x = box.current; if (x) { x.style.height = 'auto'; x.style.height = Math.min(260, x.scrollHeight) + 'px'; } }, [wish, phase.is]);
  if (off) return <div className="quiet"><Sparkles /><h3>{t('Assistent einschalten', 'Turn on the assistant')}</h3><p>{t('Beschreib, was erledigt werden soll, und bekomm einen fertigen Vorschlag. Läuft mit einem lokalen Modell oder mit Claude.', 'Describe the task and get a ready proposal. Works with a local model or with Claude.')}</p><button type="button" className="link" onClick={() => void closeFlow().then(() => useStore.setState({ view: 'settings' }))}>{t('Zu den Einstellungen', 'Open settings')}</button></div>;
  return (
    <div className="form">
      {about && <div className="err box about"><span>{about.error}</span><IconButton icon={X} label={t('Fehler nicht mehr mitgeben', 'Leave out this error')} onClick={() => put({ about: undefined })} /></div>}
      {phase.is !== 'check' && <form className="ask" onSubmit={e => { e.preventDefault(); if (phase.is === 'idle' || phase.is === 'done') void prepare(); }}>
        <textarea ref={box} rows={3} value={wish} disabled={phase.is === 'busy'} placeholder={about ? t('Was sollte passieren? (freiwillig)', 'What should have happened? (optional)') : t('Lies alle PDFs im Ordner Rechnungen und schreib die Beträge in eine Excel-Liste', 'Read all PDFs in the Invoices folder and write the amounts to an Excel list')} aria-label={t('Wunsch', 'Request')} onChange={e => put({ wish: e.target.value })}
          onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); e.currentTarget.form!.requestSubmit(); } }} />
        <button className="send" disabled={phase.is === 'busy' || (!wish.trim() && !about)} aria-label={t('Fragen', 'Ask')} title={t('Fragen', 'Ask')}><ArrowUp /></button></form>}
      {phase.is === 'check' && <section><h4>{t('Das geht an ', 'This goes to ')}{phase.m.target}</h4><pre className="sent">{phase.m.user}</pre><details><summary>{t('Anleitung für das Modell (immer gleich)', 'Instructions for the model (always the same)')}</summary><pre className="sent">{phase.m.system}</pre></details>
        <p className="note">{t('Findet AblaufPilot Fehler im Vorschlag, gehen danach höchstens zwei weitere Anfragen dorthin. Sie enthalten nur den Vorschlag und die Fehler.', 'If AblaufPilot finds mistakes in the proposal, up to two more requests follow. They only hold the proposal and the mistakes.')}</p>
        <div className="pair"><button type="button" className="second" onClick={() => put({ phase: { is: 'idle' } })}>{t('Zurück', 'Back')}</button><button type="button" className="primary" autoFocus onClick={() => void send(phase.m)}>{t('Senden', 'Send')}</button></div></section>}
      {phase.is === 'busy' && <p className="busy" role="status"><LoaderCircle />{phase.stage === 'plan' ? t('Zerlegt die Aufgabe …', 'Splitting the task…') : phase.stage === 'build' ? t('Baut den Vorschlag …', 'Building the proposal…') : phase.stage === 'repair' ? t('Prüft und verbessert …', 'Checking and improving…') : t('Denkt nach …', 'Thinking…')}<button type="button" className="link" onClick={() => void call('ai.cancel')}>{t('Abbrechen', 'Cancel')}</button></p>}
      {phase.is === 'done' && <section>
        <p className="answer">{phase.a.text}</p>
        {phase.a.steps.length > 0 && <><div className="offers"><Tree l={phase.a.steps} /></div>
          {phase.a.risky && <p className="err box">{t('Der Vorschlag löscht oder beendet etwas. Bitte vor dem Start genau ansehen.', 'The proposal deletes or ends something. Please check it before running.')}</p>}
          {phase.a.notes.length > 0 && <p className="note"><b>{t('Das musst du noch richten:', 'You still have to fix this:')}</b></p>}
          {phase.a.notes.map((n, i) => <p className="note" key={i}>{n}</p>)}
          <button type="button" className="primary" onClick={() => { insertAnswer(phase.a); put({ phase: { is: 'idle' }, wish: '', about: undefined }); }}>{t('Einfügen', 'Insert')}</button>
          <p className="hint">{t('Es läuft nichts von allein. Strg+Z nimmt das Einfügen zurück.', 'Nothing runs by itself. Ctrl+Z takes the insertion back.')}</p></>}</section>}
    </div>
  );
}
