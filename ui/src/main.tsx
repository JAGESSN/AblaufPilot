import { X } from 'lucide-react';
import { AnimatePresence, motion, MotionConfig, useReducedMotion } from 'motion/react';
import { useEffect } from 'react';
import { createRoot } from 'react-dom/client';
import { assistantKey } from './Assistant';
import { Designer, spring } from './Designer';
import { DragLayer } from './drag';
import { Help, helpKey, helpKeys, helpOpen, useHelpOpen } from './Help';
import { Paper } from './Paper';
import { Home, SettingsPage, Shell } from './Home';
import { Palette } from './Palette';
import { createFlow, dismiss, duplicateSteps, init, pack, paste, playPause, redo, deleteSteps, start, stepOnce, stop, t, toggleBreak, toggleSteps, undo, useStore } from './store';
import { HistoryPage, TriggersPage } from './Triggers';
import { Requests } from './Requests';
import { TourLayer, tourKey } from './Tour';
import { PopLayer } from './ui';
import './style.css';

const typing = (e: Event) => { const x = e.target as HTMLElement; return !!x.closest?.('input, textarea, select, [contenteditable]'); };
function keys(e: KeyboardEvent) {
  const s = useStore.getState(), k = e.key.toLowerCase(), mod = e.ctrlKey && !e.altKey, d = !!s.doc;
  const go = (f: () => unknown) => { e.preventDefault(); f(); };
  if (e.key === 'Escape' && tourKey()) return e.preventDefault();
  if (helpOpen()) return helpKeys(e);
  if (e.key === 'F1') return go(helpKey);
  if (mod && k === 'k') return go(() => useStore.setState({ palette: !s.palette }));
  if (s.palette) return;
  if (mod && k === 'i') return go(assistantKey);
  if (mod && k === 'n') return go(createFlow);
  if (e.key === 'F5' && d) return go(() => (e.shiftKey ? stop() : e.altKey ? s.sel[0] && start({ startAt: s.sel[0] }) : playPause()));
  if (e.key === 'F5' || (mod && (k === 'r' || k === 'p' || k === 'f'))) return go(() => k === 'f' && (document.querySelector<HTMLInputElement>('.search input'))?.focus());
  if (!d) return;
  if (e.key === 'F10') return go(stepOnce);
  if (e.key === 'F9') return go(() => s.sel.forEach(toggleBreak));
  // Undo covers the whole flow, also while typing where the fields only mirror it. Fields with a text of their own undo that.
  // The empty field of the assistant has nothing of its own to undo.
  const el = e.target as HTMLElement, blank = el.id === 'ask' && !(el as HTMLTextAreaElement).value;
  if (typing(e) && !blank && !el.closest('.side.right .form, .pop .form:not(form)')) return;
  if ((e.target as HTMLElement).closest?.('[data-own]')) return;
  if (mod && k === 'z') return go(e.shiftKey ? redo : undo);
  if (mod && k === 'y') return go(redo);
  if (typing(e)) return;
  if (mod && k === 'd') return go(() => duplicateSteps());
  if (mod && k === 'e') return go(() => toggleSteps());
  if (mod && k === 'a') return go(() => { const ids = [...document.querySelectorAll<HTMLElement>('#steps [data-row=step]')].map(x => x.dataset.step!); useStore.setState({ sel: ids }); });
}
function clip(e: ClipboardEvent) {
  if (typing(e) || helpOpen() || !useStore.getState().doc || (e.type !== 'paste' && !getSelection()?.isCollapsed)) return;
  if (e.type === 'paste') { if (paste(e.clipboardData?.getData('text') ?? '')) e.preventDefault(); return; }
  const p = pack();
  if (!p) return;
  e.clipboardData!.setData('text', JSON.stringify(p, null, 2)); e.preventDefault();
  if (e.type === 'cut') deleteSteps();
}

function Toasts() {
  const toasts = useStore(s => s.toasts), calm = useReducedMotion();
  const away = calm ? { opacity: 0 } : { opacity: 0, y: 24, scale: 0.96 };
  return <div className="toasts" role="status">{<AnimatePresence>{toasts.map(x => <motion.div layout={!calm} key={x.id} className={'toast' + (x.bad ? ' bad' : '')} initial={away} animate={{ opacity: 1, y: 0, scale: 1 }} exit={away} transition={spring}><span>{x.text}</span>{x.action && <button type="button" className="link" onClick={() => { x.action!.run(); dismiss(x.id); }}>{x.action.label}</button>}<button type="button" className="icon" aria-label={t('Schließen', 'Close')} onClick={() => dismiss(x.id)}><X /></button></motion.div>)}</AnimatePresence>}</div>;
}
function App() {
  const { ready, view, settings } = useStore(), help = useHelpOpen();
  useEffect(() => { document.documentElement.lang = settings.language; }, [settings.language]);
  useEffect(() => {
    window.addEventListener('keydown', keys); for (const n of ['copy', 'cut', 'paste'] as const) document.addEventListener(n, clip);
    const no = (e: DragEvent) => e.preventDefault(); window.addEventListener('dragover', no); window.addEventListener('drop', no);
    return () => { window.removeEventListener('keydown', keys); for (const n of ['copy', 'cut', 'paste'] as const) document.removeEventListener(n, clip); window.removeEventListener('dragover', no); window.removeEventListener('drop', no); };
  }, []);
  if (!ready) return null;
  return <MotionConfig reducedMotion="user" key={settings.language}><div className="stage" inert={help}>{view === 'designer' ? <Designer /> : <Shell>{view === 'settings' ? <SettingsPage /> : view === 'triggers' ? <TriggersPage /> : view === 'history' ? <HistoryPage /> : <Home />}</Shell>}</div><Help /><Paper /><Palette /><DragLayer /><PopLayer /><TourLayer /><Toasts /><Requests /></MotionConfig>;
}
const el = document.getElementById('root')!;
init().then(() => createRoot(el).render(<App />), e => { el.textContent = String(e.message ?? e); });
