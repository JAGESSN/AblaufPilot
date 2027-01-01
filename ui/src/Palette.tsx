import { Search } from 'lucide-react';
import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { openAssistant } from './Assistant';
import { openHelp, printHelp, saveHelp } from './Help';
import { search } from './search';
import { startTour } from './Tour';
import { TOURS } from './tours';
import { addAction, addSubflow, closeFlow, createFlow, deleteSteps, duplicateSteps, goTo, openFlow, playPause, record, redo, sapScript, setSettings, start, stepOnce, stop, t, toggleBreak, toggleSteps, tx, undo, useStore, veil } from './store';
import { all } from './tree';
import { ActionIcon } from './ui';

interface Cmd { id: string; title: string; extra: string; kind: string; keys?: string; icon?: ReactNode; run: () => void }
const set = useStore.setState;

export function Palette() {
  const open = useStore(s => s.palette);
  return open ? <Box /> : null;
}
function Box() {
  const s = useStore(), [q, setQ] = useState(''), [at, setAt] = useState(0), list = useRef<HTMLDivElement>(null), back = useRef(document.activeElement as HTMLElement);
  const close = () => { set({ palette: false }); requestAnimationFrame(() => (back.current?.isConnected && back.current !== document.body ? back.current : document.getElementById('steps'))?.focus()); };
  const cmds = useMemo<Cmd[]>(() => {
    const c = (title: string, run: () => void, keys?: string, extra = ''): Cmd => ({ id: 'c' + title, title, extra, kind: t('Befehl', 'Command'), keys, run }), r: Cmd[] = [];
    if (s.doc) {
      r.push(c(s.run ? (s.run.state === 'paused' ? t('Fortsetzen', 'Resume') : t('Anhalten', 'Pause')) : t('Flow starten', 'Run flow'), () => void playPause(), 'F5'), c(t('Einzelschritt', 'Step'), () => void stepOnce(), 'F10'));
      if (s.run) r.push(c(t('Stoppen', 'Stop'), () => void stop(), t('Umschalt+F5', 'Shift+F5')));
      if (s.sel.length) r.push(c(t('Ab hier ausführen', 'Run from here'), () => void start({ startAt: s.sel[0] }), 'Alt+F5'), c(t('Haltepunkt umschalten', 'Toggle breakpoint'), () => s.sel.forEach(toggleBreak), 'F9'), c(t('Auswahl duplizieren', 'Duplicate selection'), () => duplicateSteps(), t('Strg+D', 'Ctrl+D')), c(t('Auswahl aktivieren oder deaktivieren', 'Enable or disable selection'), () => toggleSteps(), t('Strg+E', 'Ctrl+E')), c(t('Auswahl löschen', 'Delete selection'), () => deleteSteps(), t('Entf', 'Del')));
      if (s.past.length) r.push(c(t('Rückgängig', 'Undo'), undo, t('Strg+Z', 'Ctrl+Z')));
      if (s.future.length) r.push(c(t('Wiederholen', 'Redo'), redo, t('Strg+Y', 'Ctrl+Y')));
      if (!s.run) r.push(c(t('Windows-Programm aufzeichnen', 'Record a Windows app'), () => void record('desktop'), undefined, 'recorder aufnahme'), c(t('Geöffneten Browser aufzeichnen', 'Record the open browser'), () => void record('web'), undefined, 'recorder aufnahme web'),
        c(t('SAP GUI aufzeichnen', 'Record SAP GUI'), () => void record('sap'), undefined, 'recorder aufnahme'), c(t('SAP Fiori im geöffneten Browser aufzeichnen', 'Record SAP Fiori in the open browser'), () => void record('fiori'), undefined, 'recorder aufnahme ui5 launchpad'), c(t('SAP-Skript einfügen', 'Insert SAP script'), () => void sapScript(), undefined, 'vbs import recorder'));
      r.push(c(t('Subflow hinzufügen', 'Add subflow'), addSubflow), c(t('Protokoll zeigen', 'Show log'), () => set({ drawer: 'log' })), c(t('Hinweise zeigen', 'Show issues'), () => set({ drawer: 'issues' })), c(t('Alle Flows', 'All flows'), () => void closeFlow()));
      r.push(...s.list.map(d => ({ id: 'a' + d.id, title: tx(d.name), extra: `${d.name.de} ${d.name.en} ${d.keywords} ${tx(d.about)} ${Object.values(s.groups.find(g => g.id === d.group)!.name).join(' ')}`, kind: tx(s.groups.find(g => g.id === d.group)!.name), icon: <ActionIcon def={d} small />, run: () => addAction(d.id) })));
      if (q.trim()) for (const sub of s.doc.flow.subflows) for (const x of all(sub.steps)) { const d = s.defs[x.action], v = Object.entries(x.params).map(p => veil(...p)).join(' '); if (v) r.push({ id: 's' + x.id, title: v.slice(0, 80), extra: d ? tx(d.name) : '', kind: t('Im Flow', 'In this flow'), icon: <ActionIcon def={d} small />, run: () => goTo(sub.name, x.id) }); }
    }
    r.push(c(t('Assistent fragen', 'Ask the assistant'), () => openAssistant(true), t('Strg+I', 'Ctrl+I'), 'ki ai frage question'));
    r.push(c(t('Hilfe öffnen', 'Open help'), () => void openHelp(), 'F1', 'handbuch anleitung manual'), c(t('Handbuch drucken', 'Print the manual'), () => void printHelp('manual'), undefined, 'hilfe help'), c(t('Handbuch als PDF speichern', 'Save the manual as a PDF'), () => void saveHelp('manual'), undefined, 'hilfe help export drucken print'));
    r.push(...TOURS.map(x => c(t('Führung: ', 'Tour: ') + t(x.de, x.en), () => startTour(x.id), undefined, 'zeig show guide tour hilfe help')));
    r.push(c(t('Neuer Flow', 'New flow'), () => void createFlow(), t('Strg+N', 'Ctrl+N')), c(t('Einstellungen', 'Settings'), () => void closeFlow('settings')), c(t('Auslöser', 'Triggers'), () => void closeFlow('triggers'), undefined, 'zeitplan schedule'), c(t('Verlauf', 'History'), () => void closeFlow('history')));
    r.push(c(t('Helles Design', 'Light appearance'), () => void setSettings({ theme: 'light' })), c(t('Dunkles Design', 'Dark appearance'), () => void setSettings({ theme: 'dark' })), c(t('Design wie Windows', 'Appearance like Windows'), () => void setSettings({ theme: 'system' })), c(t('Switch to English', 'Auf Deutsch umstellen'), () => void setSettings({ language: t('en', 'de') as 'de' }), undefined, 'sprache language'));
    r.push(...s.flows.filter(f => f.name !== s.doc?.flow.name).map(f => ({ id: 'f' + f.name, title: f.name, extra: f.description, kind: 'Flow', run: () => void openFlow(f.name) })));
    return r;
  }, [s, !!q.trim()]);
  const hits = useMemo(() => search(q, cmds, c => c.title, c => c.extra).slice(0, 60), [q, cmds]);
  useEffect(() => { list.current?.children[at]?.scrollIntoView({ block: 'nearest' }); }, [at]);
  const go = (c?: Cmd) => { if (!c) return; close(); c.run(); };
  return (
    <div className="scrim clear" onPointerDown={e => e.target === e.currentTarget && close()}>
      <div className="palette" role="dialog" aria-modal aria-label={t('Befehle', 'Commands')}>
        <div className="search big"><Search /><input autoFocus value={q} spellCheck={false} role="combobox" aria-expanded aria-controls="hits" aria-activedescendant={'h' + at} placeholder={s.doc ? t('Aktion, Befehl oder Flow', 'Action, command or flow') : t('Befehl oder Flow', 'Command or flow')} onChange={e => { setQ(e.target.value); setAt(0); }}
          onKeyDown={e => { if (e.key === 'ArrowDown') { e.preventDefault(); setAt(Math.min(hits.length - 1, at + 1)); } else if (e.key === 'ArrowUp') { e.preventDefault(); setAt(Math.max(0, at - 1)); } else if (e.key === 'Enter') { e.preventDefault(); go(hits[at]); } else if (e.key === 'Escape') { e.preventDefault(); close(); } else if (e.key === 'Tab') e.preventDefault(); }} /></div>
        <div className="hits" id="hits" role="listbox" ref={list}>
          {hits.map((c, i) => <button type="button" tabIndex={-1} key={c.id} id={'h' + i} role="option" aria-selected={i === at} onPointerMove={() => i !== at && setAt(i)} onClick={() => go(c)}>{c.icon ?? <span className="tile small gray"><i /></span>}<span>{c.title}</span><small>{c.kind}</small>{c.keys && <kbd>{c.keys}</kbd>}</button>)}
          {!hits.length && <p className="none">{t('Nichts gefunden.', 'Nothing found.')}</p>}
        </div>
      </div>
    </div>
  );
}
