import { CalendarClock, ChevronDown, CircleCheck, CircleSlash, CircleX, Ellipsis, FileInput, FolderOpen, History as Past, Keyboard, Plus, Power, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { call } from './bridge';
import { ago } from './Home';
import { Field } from './Inspector';
import { ask, goTo, openFlow, t, useStore, secs } from './store';
import { find, newId } from './tree';
import type { PastRun, Trigger, TriggerInfo } from './types';
import { closePop, IconButton, menuAt, popAt, Segments, Toggle } from './ui';
import { EVERY, WEEK, readCron, writeCron } from './cron';

const ICON = { schedule: CalendarClock, file: FileInput, hotkey: Keyboard, start: Power }, TONE = { schedule: 'violet', file: 'amber', hotkey: 'pink', start: 'green' };
const days = () => t('So Mo Di Mi Do Fr Sa', 'Su Mo Tu We Th Fr Sa').split(' ');

/** The simple schedules the form can show; everything else stays a cron expression. */

export function tell(x: Trigger): string {
  if (x.kind === 'start') return t('Beim Start von AblaufPilot', 'When AblaufPilot starts');
  if (x.kind === 'hotkey') return x.hotkey.replace('Ctrl', t('Strg', 'Ctrl')).replace('Shift', t('Umschalt', 'Shift'));
  if (x.kind === 'file') return (x.changed ? t('Neue oder geänderte Datei: ', 'New or changed file: ') : t('Neue Datei: ', 'New file: ')) + x.folder.replace(/\\$/, '') + '\\' + (x.pattern || '*');
  const c = readCron(x.cron);
  if (c.mode === 'cron') return t('Zeitplan ', 'Schedule ') + x.cron;
  if (c.mode === 'every') return c.n === 1 ? t('Jede Minute', 'Every minute') : t('Alle ' + c.n + ' Minuten', 'Every ' + c.n + ' minutes');
  const s = [...c.on].sort().join('');
  return (c.on.length === 7 ? t('Täglich', 'Daily') : s === '12345' ? t('Montag bis Freitag', 'Monday to Friday') : WEEK.filter(d => c.on.includes(d)).map(d => days()[d]).join(', ')) + t(' um ', ' at ') + c.at;
}
const when = (iso: string) => new Date(iso).toLocaleString(t('de', 'en'), { weekday: 'short', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });

function Schedule({ x, put }: { x: Trigger; put: (p: Partial<Trigger>) => void }) {
  const c = readCron(x.cron), [mode, setMode] = useState(c.mode), [next, setNext] = useState<string[]>([]), [bad, setBad] = useState('');
  useEffect(() => {
    let live = true;
    // Asked quietly: half-typed expressions are no error to shout about.
    const id = setTimeout(() => void call<string[]>('cron.next', { cron: x.cron }).then(l => { if (live) { setNext(l); setBad(''); } }, e => { if (live) { setNext([]); setBad((e as Error).message); } }), 150);
    return () => { live = false; clearTimeout(id); };
  }, [x.cron]);
  return <>
    <Segments label={t('Wiederholung', 'Repeat')} value={mode} set={m => { setMode(m); if (m === 'time' && c.mode !== 'time') put({ cron: '0 8 * * 1,2,3,4,5' }); if (m === 'every' && c.mode !== 'every') put({ cron: '*/15 * * * *' }); }} items={[['time', t('Uhrzeit', 'Time')], ['every', t('Abstand', 'Interval')], ['cron', 'Cron']]} />
    {mode === 'time' && c.mode === 'time' && <>
      <Field label={t('Uhrzeit', 'Time')}><input type="time" required value={c.at} aria-label={t('Uhrzeit', 'Time')} onChange={e => e.target.value && put({ cron: writeCron(e.target.value, c.on) })} /></Field>
      <Field label={t('Tage', 'Days')}><div className="days">{WEEK.map(d => <button key={d} type="button" aria-pressed={c.on.includes(d)} onClick={() => { const on = c.on.includes(d) ? c.on.filter(y => y !== d) : [...c.on, d]; if (on.length) put({ cron: writeCron(c.at, on) }); }}>{days()[d]}</button>)}</div></Field></>}
    {mode === 'every' && c.mode === 'every' && <Field label={t('Alle … Minuten', 'Every … minutes')}><div className="input select"><select value={c.n} aria-label={t('Minuten', 'Minutes')} onChange={e => put({ cron: '*/' + e.target.value + ' * * * *' })}>{EVERY.map(n => <option key={n}>{n}</option>)}</select><ChevronDown /></div></Field>}
    {mode === 'cron' && <Field label={t('Cron-Ausdruck', 'Cron expression')} error={bad} hint={t('Minute, Stunde, Tag, Monat, Wochentag', 'Minute, hour, day, month, weekday')}><input className="mono" value={x.cron} spellCheck={false} onChange={e => put({ cron: e.target.value })} /></Field>}
    {next.length > 0 && <p className="hint">{t('Nächste Läufe: ', 'Next runs: ')}{next.map(when).join(' · ')}</p>}
  </>;
}
const MODS = ['Control', 'Alt', 'Shift', 'Meta', 'AltGraph'];
function HotkeyBox({ value, put }: { value: string; put: (v: string) => void }) {
  return <Field label={t('Tastenkürzel', 'Hotkey')} hint={t('Feld anklicken und die Tasten drücken', 'Click the field and press the keys')}><input readOnly value={value.replace('Ctrl', t('Strg', 'Ctrl')).replace('Shift', t('Umschalt', 'Shift'))} placeholder={t('z. B. Strg+Alt+R', 'e.g. Ctrl+Alt+R')} aria-label={t('Tastenkürzel', 'Hotkey')} onKeyDown={e => {
    if (e.key === 'Tab' || e.key === 'Escape') return;
    e.preventDefault(); e.stopPropagation();
    // The code names the key itself, so Alt and Shift do not change what is stored.
    const k = /^Key([A-Z])$/.exec(e.code)?.[1] ?? /^Digit(\d)$/.exec(e.code)?.[1] ?? (/^F\d+$/.test(e.code) ? e.code : null);
    if (!MODS.includes(e.key) && k) put([e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', e.metaKey && 'Win', k].filter(Boolean).join('+'));
  }} /></Field>;
}

function Form({ x: start, done }: { x: Trigger; done: (l: TriggerInfo[]) => void }) {
  const [x, setX] = useState(start), flows = useStore(s => s.flows), put = (p: Partial<Trigger>) => setX(o => ({ ...o, ...p }));
  return <form className="form pad" onSubmit={async e => { e.preventDefault(); const l = await ask<TriggerInfo[]>('trigger.set', { trigger: x }); if (l) { closePop(); done(l); } }}>
    <Field label="Flow" id="tr-flow" tour="trigger-flow"><div className="input select"><select id="tr-flow" required value={x.flow} onChange={e => put({ flow: e.target.value })}><option value="" disabled>{t('Auswählen', 'Choose')}</option>{flows.map(f => <option key={f.name}>{f.name}</option>)}</select><ChevronDown /></div></Field>
    <Segments tour="trigger-when" label={t('Auslöser', 'Trigger')} value={x.kind} set={kind => put({ kind })} items={[['schedule', t('Zeitplan', 'Schedule')], ['file', t('Datei', 'File')], ['hotkey', t('Taste', 'Key')], ['start', 'Start']]} />
    {x.kind === 'schedule' && <Schedule x={x} put={put} />}
    {x.kind === 'hotkey' && <HotkeyBox value={x.hotkey} put={hotkey => put({ hotkey })} />}
    {x.kind === 'start' && <p className="hint">{t('Startet, sobald AblaufPilot geöffnet wird. Mit „Mit Windows starten“ in den Einstellungen also bei jeder Anmeldung.', 'Starts as soon as AblaufPilot opens. With "Start with Windows" in the settings that means at every sign-in.')}</p>}
    {x.kind === 'file' && <>
      <Field label={t('Ordner', 'Folder')} id="tr-dir"><div className="input"><input id="tr-dir" required value={x.folder} spellCheck={false} onChange={e => put({ folder: e.target.value })} /><button type="button" className="mini" aria-label={t('Auswählen', 'Browse')} title={t('Auswählen', 'Browse')} onClick={async () => { const f = await ask<string | null>('pickPath', { type: 'folder' }); if (f) popAt({ x: innerWidth / 2 - 180, y: 120 }, <Form x={{ ...x, folder: f }} done={done} />, 360); }}><FolderOpen /></button></div></Field>
      <Field label={t('Dateiname', 'File name')} hint={t('Der Pfad der Datei steht im Flow als %TriggerFile% bereit.', 'The flow receives the path of the file as %TriggerFile%.')}><input value={x.pattern} spellCheck={false} placeholder="*.pdf" onChange={e => put({ pattern: e.target.value })} /></Field>
      <div className="field line"><label>{t('Auch bei Änderungen', 'Also on changes')}</label><Toggle on={x.changed} set={changed => put({ changed })} label={t('Auch bei Änderungen', 'Also on changes')} /></div></>}
    <button className="primary" data-tour="trigger-save">{t('Sichern', 'Save')}</button></form>;
}

export function TriggersPage() {
  const [list, setList] = useState<TriggerInfo[] | null>(null), run = useStore(s => s.run), stamp = useStore(s => s.triggers);
  useEffect(() => { void ask<TriggerInfo[]>('triggers').then(l => l && setList(l)); }, [run, stamp]);
  const open = (at: HTMLElement, x?: Trigger) => popAt(at, <Form x={x ?? { id: newId(), flow: useStore.getState().flows[0]?.name ?? '', kind: 'schedule', enabled: true, cron: '0 8 * * 1,2,3,4,5', folder: '', pattern: '*.*', changed: false, hotkey: '' }} done={setList} />, 360);
  return (
    <div className="page narrow"><header className="hero"><h1>{t('Auslöser', 'Triggers')}</h1><button type="button" className="primary" data-tour="trigger-new" onClick={e => open(e.currentTarget)}><Plus />{t('Neuer Auslöser', 'New trigger')}</button></header>
      {list?.map(({ trigger: x, next, problem }) => { const C = ICON[x.kind]; return (
        <div className="card" key={x.id} data-tour="trigger">
          <button type="button" className="open" onClick={e => open(e.currentTarget, x)}><span className={'tile ' + (x.enabled ? TONE[x.kind] : 'gray')}><C /></span><span className="what"><b>{x.flow}</b><span>{tell(x)}</span>{problem ? <span className="bad">{problem}</span> : next && <span>{t('Nächster Lauf: ', 'Next run: ')}{when(next)}</span>}</span></button>
          <Toggle on={x.enabled} label={t('Aktiv', 'Active')} set={enabled => void ask<TriggerInfo[]>('trigger.set', { trigger: { ...x, enabled } }).then(l => l && setList(l))} />
          <IconButton icon={Ellipsis} label={t('Mehr', 'More')} onClick={e => menuAt(e.currentTarget, [{ label: t('Löschen', 'Delete'), icon: Trash2, bad: true, run: () => void ask<TriggerInfo[]>('trigger.delete', { id: x.id }).then(l => l && setList(l)) }])} />
        </div>); })}
      {list?.length === 0 && <div className="blank"><h2>{t('Flows von allein starten', 'Start flows automatically')}</h2><p>{t('Nach Zeitplan, bei neuen Dateien oder per Tastenkürzel. Kostenlos, ohne Konto.', 'On a schedule, for new files or with a hotkey. Free, without an account.')}</p></div>}
      {!!list?.length && <p className="hint center">{t('Auslöser arbeiten, solange AblaufPilot läuft, auch im Infobereich der Taskleiste.', 'Triggers work while AblaufPilot is running, also from the tray.')}</p>}</div>
  );
}

const STATE = { ok: CircleCheck, failed: CircleX, stopped: CircleSlash, missed: CircleSlash };
export function HistoryPage() {
  const [list, setList] = useState<PastRun[] | null>(null), run = useStore(s => s.run);
  useEffect(() => { if (!run) void ask<PastRun[]>('history').then(l => l && setList(l)); }, [run]);
  const show = async (p: PastRun) => { await openFlow(p.flow); const d = useStore.getState().doc, at = p.errorStep && d?.flow.name === p.flow && d.flow.subflows.find(x => find(x.steps, p.errorStep!)); if (at) goTo(at.name, p.errorStep!); };
  const why: Record<string, string> = { '@manual': t('Von Hand', 'Manual'), '@cli': t('Befehlszeile', 'Command line'), '@hotkey': t('Tastenkürzel', 'Hotkey'), '@start': t('Start von AblaufPilot', 'AblaufPilot started'), '@schedule': t('Zeitplan', 'Schedule') };
  const text = { ok: t('Fertig', 'Finished'), failed: t('Fehler', 'Failed'), stopped: t('Gestoppt', 'Stopped'), missed: t('Verpasst, Computer war im Standby', 'Missed, the computer was asleep') };
  return (
    <div className="page narrow"><header className="hero"><h1>{t('Verlauf', 'History')}</h1></header>
      {!!list?.length && <section className="panel past">{list.map((p, i) => { const C = STATE[p.state]; return (
        <button type="button" key={p.at + i} className={'pastrun ' + p.state} onClick={() => void show(p)} title={new Date(p.at).toLocaleString(t('de', 'en'))}><C /><span className="what"><b>{p.flow}</b><span>{p.error ?? text[p.state] + (p.state === 'missed' ? '' : ' · ' + secs(p.ms))}</span></span><small>{why[p.reason] ?? p.reason}<br />{ago(p.at)}</small></button>); })}</section>}
      {list?.length === 0 && <div className="blank"><Past /><h2>{t('Noch nichts gelaufen', 'Nothing has run yet')}</h2><p>{t('Hier siehst du, welcher Flow wann lief und woran er scheiterte.', 'See which flow ran when, and why it failed.')}</p></div>}</div>
  );
}
