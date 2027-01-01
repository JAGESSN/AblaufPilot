import { AppWindow, ArrowLeft, Building2, Check, Circle, CircleAlert, CircleHelp, Command, FileCode, Globe, Pause, Play, Plus, Redo2, ScrollText, Sparkles, Square, StepForward, TriangleAlert, Undo2, X } from 'lucide-react';
import { AnimatePresence, motion, useReducedMotion } from 'motion/react';
import { useEffect, useRef, useState } from 'react';
import { explain } from './Assistant';
import { openHelp } from './Help';
import { Inspector } from './Inspector';
import { Library } from './Library';
import { Steps } from './Steps';
import { addSubflow, closeFlow, deleteSubflow, goTo, playPause, record, redo, renameFlow, renameSubflow, sapScript, stepOnce, stop, subName, t, undo, useStore, secs } from './store';
import { find } from './tree';
import { closePop, IconButton, menuAt, popAt, Splitter } from './ui';

const set = useStore.setState;
export const spring = { type: 'spring', bounce: 0, duration: 0.35 } as const;

function Title() {
  const name = useStore(s => s.doc!.flow.name), fresh = useStore(s => s.fresh), [v, setV] = useState(name), ref = useRef<HTMLInputElement>(null);
  useEffect(() => setV(name), [name]);
  useEffect(() => { if (fresh) { ref.current?.focus(); ref.current?.select(); set({ fresh: false }); } }, [fresh]);
  const done = () => { if (v.trim() && v.trim() !== name) void renameFlow(name, v).then(() => setV(useStore.getState().doc?.flow.name ?? name)); else setV(name); };
  return <span className="title" data-tour="title"><i aria-hidden>{v || ' '}</i><input ref={ref} value={v} aria-label={t('Name des Flows', 'Flow name')} spellCheck={false} maxLength={100} onChange={e => setV(e.target.value)} onBlur={done}
    onKeyDown={e => { if (e.key === 'Enter') { e.currentTarget.blur(); document.getElementById('steps')?.focus(); } if (e.key === 'Escape') { setV(name); requestAnimationFrame(() => ref.current?.blur()); } }} /></span>;
}

/** Asks for the page first; without an address the browser that is already open is used. */
export function WebStart({ go }: { go: (url: string) => void }) {
  const [url, setUrl] = useState('');
  return <form className="form pad" onSubmit={e => { e.preventDefault(); closePop(); go(url.trim() && !/^[a-z][a-z0-9+.-]*:/i.test(url.trim()) ? 'https://' + url.trim() : url.trim()); }}>
    <div className="field"><label htmlFor="web-url">{t('Adresse der Seite', 'Page address')}</label><input id="web-url" autoFocus value={url} spellCheck={false} placeholder="https://…" onChange={e => setUrl(e.target.value)} /><p className="hint">{t('Leer lassen, um den von AblaufPilot geöffneten Browser zu nehmen.', 'Leave empty to use the browser AblaufPilot has open.')}</p></div>
    <button className="primary">{t('Los', 'Go')}</button></form>;
}
function Bar() {
  const { run, past, future, saving, doc } = useStore();
  const here = run?.flow === doc!.flow.name, paused = run?.state === 'paused';
  return (
    <header className="bar">
      <div className="lhs"><IconButton tour="back" icon={ArrowLeft} label={t('Alle Flows', 'All flows')} onClick={() => void closeFlow()} /><Title /><span className={'saved' + (saving ? ' busy' : '')} title={saving ? t('Wird gespeichert', 'Saving') : t('Gespeichert', 'Saved')}><Check /></span></div>
      <div className="controls" role="toolbar" aria-label={t('Ausführen', 'Run')}>
        <IconButton tour="step" icon={StepForward} label={t('Einzelschritt', 'Step')} keys="F10" disabled={!!run && (!here || !paused)} onClick={() => void stepOnce()} />
        <IconButton tour="play" className="play" icon={run && !paused ? Pause : Play} label={!run ? t('Starten', 'Run') : paused ? t('Fortsetzen', 'Resume') : t('Anhalten', 'Pause')} keys="F5" disabled={!!run && !here} onClick={() => void playPause()} />
        <IconButton icon={Square} label={t('Stoppen', 'Stop')} keys={t('Umschalt+F5', 'Shift+F5')} disabled={!run} onClick={() => void stop()} />
        <IconButton tour="record" className="rec" icon={Circle} label={t('Aufzeichnen', 'Record')} disabled={!!run} onClick={e => { const at = e.currentTarget; menuAt(at, [{ label: t('Windows-Programm', 'Windows app'), icon: AppWindow, tour: 'record-app', run: () => void record('desktop') }, { label: t('Webseite', 'Web page'), icon: Globe, run: () => popAt(at, <WebStart go={url => void record('web', url)} />, 300) }, { label: 'SAP GUI', icon: Building2, run: () => void record('sap') }, { label: 'SAP Fiori', icon: Building2, run: () => popAt(at, <WebStart go={url => void record('fiori', url)} />, 300) }, { label: t('SAP-Skript einfügen (.vbs)', 'Insert SAP script (.vbs)'), icon: FileCode, run: () => void sapScript() }]); }} />
      </div>
      <div className="rhs"><IconButton icon={Undo2} label={t('Rückgängig', 'Undo')} keys={t('Strg+Z', 'Ctrl+Z')} disabled={!past.length} onClick={undo} /><IconButton icon={Redo2} label={t('Wiederholen', 'Redo')} keys={t('Strg+Y', 'Ctrl+Y')} disabled={!future.length} onClick={redo} />
        <IconButton icon={Command} label={t('Befehle', 'Commands')} keys={t('Strg+K', 'Ctrl+K')} onClick={() => set({ palette: true })} /><IconButton tour="help" icon={CircleHelp} label={t('Hilfe', 'Help')} keys="F1" onClick={() => void openHelp()} /></div>
    </header>
  );
}

function Tabs() {
  const { doc, sub, issues } = useStore(), [edit, setEdit] = useState<string | null>(null), row = useRef<HTMLDivElement>(null);
  // An issue, a breakpoint or a new subflow can choose a tab that is out of sight.
  useEffect(() => { row.current?.querySelector('[aria-selected=true]')?.scrollIntoView({ block: 'nearest', inline: 'nearest' }); }, [sub]);
  return (
    <div className="subs" role="tablist" aria-label="Subflows" ref={row}>
      {doc!.flow.subflows.map(x => edit === x.name
        ? <input key={x.name} autoFocus defaultValue={x.name} size={Math.max(6, x.name.length)} spellCheck={false} onFocus={e => e.target.select()} onBlur={e => { renameSubflow(x.name, e.target.value); setEdit(null); }} onKeyDown={e => { if (e.key === 'Enter') e.currentTarget.blur(); if (e.key === 'Escape') { e.currentTarget.value = x.name; e.currentTarget.blur(); } }} />
        : <button key={x.name} type="button" role="tab" aria-selected={x.name === sub} className={issues.some(i => i.subflow === x.name && i.level === 'error') ? 'bad' : ''} onClick={() => x.name !== sub && goTo(x.name)} onDoubleClick={() => x.name !== 'Main' && setEdit(x.name)}
          onContextMenu={e => { e.preventDefault(); if (x.name !== 'Main') menuAt({ x: e.clientX, y: e.clientY }, [{ label: t('Umbenennen', 'Rename'), run: () => setEdit(x.name) }, { label: t('Löschen', 'Delete'), bad: true, run: () => deleteSubflow(x.name) }]); }}>{subName(x.name)}</button>)}
      <IconButton icon={Plus} label={t('Subflow hinzufügen', 'Add subflow')} onClick={addSubflow} />
    </div>
  );
}

function Status() {
  const { run, result, issues, log, drawer, doc } = useStore();
  const errors = issues.filter(i => i.level === 'error').length;
  const flip = (d: 'log' | 'issues') => set({ drawer: drawer === d ? null : d });
  return (
    <footer className="status">
      <button type="button" data-tour="issues" aria-pressed={drawer === 'issues'} className={errors ? 'bad' : ''} onClick={() => flip('issues')}>{issues.length ? <TriangleAlert /> : <Check />}{issues.length ? t(`${issues.length} ${issues.length === 1 ? 'Hinweis' : 'Hinweise'}`, `${issues.length} ${issues.length === 1 ? 'issue' : 'issues'}`) : t('Keine Hinweise', 'No issues')}</button>
      <button type="button" data-tour="log" aria-pressed={drawer === 'log'} onClick={() => flip('log')}><ScrollText />{t('Protokoll', 'Log')}{log.length > 0 && <small>{log.length}</small>}</button>
      <span className="grow" />
      <span role="status" className={'state' + (result && !result.ok && !result.cancelled ? ' bad' : '')}>{run ? (run.flow !== doc!.flow.name ? run.flow + ': ' : '') + (run.state === 'paused' ? t('Angehalten', 'Paused') : t('Läuft …', 'Running…')) : result ? (result.ok ? t('Fertig in ', 'Finished in ') + secs(result.ms) : result.cancelled ? t('Gestoppt', 'Stopped') : <><CircleAlert />{result.error}</>) : ''}</span>
      {!run && result && !result.ok && !result.cancelled && <button type="button" onClick={() => explain(result.error ?? '', result.errorStep)}><Sparkles />{t('Erklären', 'Explain')}</button>}
    </footer>
  );
}

function Drawer() {
  const { drawer, log, issues, defs, doc } = useStore(), end = useRef<HTMLDivElement>(null), calm = useReducedMotion();
  const stick = useRef(true);
  useEffect(() => { if (stick.current) end.current?.scrollTo(0, end.current.scrollHeight); }, [log, drawer]);
  const where = (id?: string) => { const x = id && doc!.flow.subflows.find(s => find(s.steps, id)); if (x) goTo(x.name, id); };
  const act = (sub: string, id: string) => { const a = find(doc!.flow.subflows.find(x => x.name === sub)?.steps ?? [], id)?.step.action, d = a && defs[a]; return d ? t(d.name.de, d.name.en) : a; };
  return (
    <AnimatePresence initial={false}>
      {drawer && <motion.section className="drawer" key="drawer" data-tour="drawer" aria-label={drawer === 'log' ? t('Protokoll', 'Log') : t('Hinweise', 'Issues')} initial={calm ? { opacity: 0 } : { y: '105%' }} animate={{ y: 0, opacity: 1 }} exit={calm ? { opacity: 0 } : { y: '105%' }} transition={spring}>
        <Splitter side="top" id="drawer" min={120} max={520} def={220} />
        <IconButton className="close" icon={X} label={t('Schließen', 'Close')} onClick={() => set({ drawer: null })} />
        <div className="scroll" ref={end} onScroll={e => { const x = e.currentTarget; stick.current = x.scrollHeight - x.scrollTop - x.clientHeight < 30; }}>
          {drawer === 'log' ? (log.length ? log.map((l, i) => <button type="button" key={i} className={'logline ' + l.level} onClick={() => where(l.step)}><time>{l.at}</time><span>{l.text}</span></button>) : <p className="none">{t('Hier steht, was der Flow beim Laufen meldet.', 'Messages from the running flow appear here.')}</p>)
            : issues.length ? issues.map((i, n) => <button type="button" key={n} className={'logline ' + i.level} onClick={() => goTo(i.subflow, i.stepId)}><TriangleAlert /><b>{act(i.subflow, i.stepId)}</b><span>{i.message}</span></button>) : <p className="none">{t('Alles in Ordnung.', 'Everything is fine.')}</p>}
        </div>
      </motion.section>}
    </AnimatePresence>
  );
}

export function Designer() {
  return (
    <div className="designer">
      <Library /><Splitter side="left" id="left" min={200} max={420} def={270} />
      <main><Steps /><div className="top"><Bar /><Tabs /></div><Drawer /><Status /></main>
      <Splitter side="right" id="right" min={260} max={560} def={330} /><Inspector />
    </div>
  );
}
