import { Bot, TriangleAlert } from 'lucide-react';
import { AnimatePresence, motion, useReducedMotion } from 'motion/react';
import { useEffect, useState } from 'react';
import { spring } from './Designer';
import { ask, openFlow, t, useStore } from './store';
import { tell } from './Triggers';
import type { AgentRequest } from './types';

const LIMIT = 6;
function Sheet({ r, more }: { r: AgentRequest; more: number }) {
  const [armed, setArmed] = useState(false), [all, setAll] = useState(false), calm = useReducedMotion();
  // The window comes up by itself. A click or key that was meant for something else must not count as a yes.
  useEffect(() => { const id = setTimeout(() => setArmed(true), 700); return () => clearTimeout(id); }, []);
  const answer = (a: 'once' | 'always' | 'no') => void ask('agent.answer', { id: r.id, answer: a });
  const what = { run: t('möchte einen Flow starten', 'wants to run a flow'), trigger: t('möchte einen Auslöser sichern', 'wants to save a trigger'), change: t('möchte einen Flow ändern, den ein Auslöser startet', 'wants to change a flow that a trigger starts'), delete: t('möchte einen Flow löschen, den ein Auslöser startet', 'wants to delete a flow that a trigger starts') }[r.kind];
  const away = calm ? { opacity: 0 } : { opacity: 0, y: -28, scale: 0.96, filter: 'blur(6px)' };
  const notes = all ? r.notes : r.notes.slice(0, LIMIT), inputs = Object.entries(r.inputs);
  return <motion.section className="request" role="alertdialog" aria-labelledby="req-t" aria-describedby="req-f" initial={away} animate={{ opacity: 1, y: 0, scale: 1, filter: 'blur(0px)' }} exit={away} transition={spring}>
    <header><span className="tile blue"><Bot /></span><div><p id="req-t"><b>{r.agent}</b> {what}</p><h2 id="req-f">{r.flow}</h2></div>{more > 0 && <small>{t('noch ' + more, more + ' more')}</small>}</header>
    <div className="facts">
      {r.trigger && <p><b>{r.trigger.enabled ? t('Startet von allein: ', 'Starts on its own: ') : t('Pausiert: ', 'Paused: ')}</b>{tell(r.trigger)}</p>}
      {inputs.length > 0 && <dl>{inputs.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>}
      {r.dynamic && <p className="warned"><TriangleAlert />{t('Welchen Flow er aufruft, steht erst beim Ausführen fest. Deshalb wird jedes Mal gefragt.', 'Which flow it calls is only known while it runs, so you are asked every time.')}</p>}
      {notes.length > 0 && <ul>{notes.map((n, i) => <li key={i} className={n.risky ? 'risky' : ''}><b>{n.risky && <TriangleAlert />}{n.action}{n.flow && <small>{n.flow}</small>}</b>{n.text && <pre>{n.text}</pre>}</li>)}</ul>}
      {r.notes.length > LIMIT && !all && <button type="button" className="link" onClick={() => setAll(true)}>{t('Alle ' + r.notes.length + ' anzeigen', 'Show all ' + r.notes.length)}</button>}
      {r.rest.length > 0 && <p className="hint">{notes.length > 0 ? t('Außerdem: ', 'Also: ') : t('Schritte: ', 'Steps: ')}{r.rest.join(', ')}</p>}
      {r.calls.length > 0 && <p className="hint">{t('Ruft auf: ', 'Calls: ')}{r.calls.join(', ')}</p>}
    </div>
    <footer>
      <button type="button" className="link" onClick={() => void openFlow(r.flow)}>{r.kind === 'change' ? t('Jetzigen Stand ansehen', 'View current state') : t('Flow ansehen', 'View flow')}</button><span />
      <button type="button" className="second" disabled={!armed} onClick={() => answer('no')}>{t('Ablehnen', 'Decline')}</button>
      {r.canRemember && <button type="button" className="second" disabled={!armed} title={t('Gilt für genau diesen Inhalt und diese Eingaben. Jede Änderung hebt es auf.', 'Holds for exactly this content and these inputs. Any change ends it.')} onClick={() => answer('always')}>{t('Immer erlauben', 'Always allow')}</button>}
      <button type="button" className="primary" disabled={!armed} onClick={() => answer('once')}>{r.kind === 'run' ? t('Einmal erlauben', 'Allow once') : t('Erlauben', 'Allow')}</button>
    </footer>
  </motion.section>;
}
/** Questions of agents float above everything without blocking it, so the flow behind can be looked at first. */
export function Requests() {
  const list = useStore(s => s.requests), r = list[0];
  return <div className="requests"><AnimatePresence mode="popLayout">{r && <Sheet key={r.id} r={r} more={list.length - 1} />}</AnimatePresence></div>;
}
