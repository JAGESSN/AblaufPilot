import { call, on } from './bridge';
import { AgentsPanel } from './Agents';
import { CalendarClock, CircleHelp, Compass, CopyPlus, FileClock, Ellipsis, FolderOpen, History, KeyRound, Pause, Play, Plus, Search, Settings2, Sparkles, Square, Trash2, Workflow } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { create } from 'zustand';
import { search } from './search';
import { ask, createFlow, deleteFlow, duplicateFlow, openFlow, restoreVersion, setSettings, start, stop, t, toast, useStore } from './store';
import type { FlowInfo, Settings } from './types';
import { Field } from './Inspector';
import { AssistantPanel, openAssistant } from './Assistant';
import { openHelp } from './Help';
import { startTour } from './Tour';
import { closePop, IconButton, menuAt, popAt, Segments, Toggle } from './ui';

const set = useStore.setState;
export function ago(iso: string) {
  const s = (Date.now() - +new Date(iso)) / 1000, f = new Intl.RelativeTimeFormat(t('de', 'en'), { numeric: 'auto' });
  return s < 60 ? t('gerade eben', 'just now') : s < 3600 ? f.format(-Math.round(s / 60), 'minute') : s < 86400 ? f.format(-Math.round(s / 3600), 'hour') : s < 2592000 ? f.format(-Math.round(s / 86400), 'day') : new Date(iso).toLocaleDateString(t('de', 'en'));
}
interface Version { id: string; by: string; at: string; steps: number }
function Versions({ name }: { name: string }) {
  const [l, setL] = useState<Version[]>();
  useEffect(() => { void ask<Version[]>('flow.versions', { name }).then(v => setL(v ?? [])); }, [name]);
  if (!l) return null;
  return <div className="menu flat versions">{l.map(v => <button key={v.id} type="button" title={t('Diesen Stand zurückholen', 'Bring back this version')} onClick={() => { closePop(); void restoreVersion(name, v.id); }}><FileClock /><span>{new Date(v.at).toLocaleString(t('de', 'en'), { dateStyle: 'medium', timeStyle: 'short' })}<small>{v.by === '@restore' ? t('vor dem Zurückholen', 'before going back') : t('vor Änderung durch ', 'before a change by ') + v.by} · {t(`${v.steps} ${v.steps === 1 ? 'Aktion' : 'Aktionen'}`, `${v.steps} ${v.steps === 1 ? 'action' : 'actions'}`)}</small></span></button>)}
    {!l.length && <p className="none">{t('Noch keine. Bevor ein Agent einen Flow ändert, wird der alte Stand hier aufgehoben.', 'None yet. Before an agent changes a flow, the old state is kept here.')}</p>}</div>;
}
function Card({ f }: { f: FlowInfo }) {
  const run = useStore(s => s.run), mine = run?.flow === f.name;
  const menu = (at: HTMLElement | { x: number; y: number }) => menuAt(at, [
    { label: t('Duplizieren', 'Duplicate'), icon: CopyPlus, run: () => void duplicateFlow(f.name) }, { label: t('Ordner öffnen', 'Open folder'), icon: FolderOpen, run: () => void ask('flow.folder', { name: f.name }) }, { label: t('Frühere Versionen', 'Earlier versions'), icon: FileClock, run: () => popAt(at, <Versions name={f.name} />, 340) }, null,
    { label: t('In den Papierkorb', 'Move to recycle bin'), icon: Trash2, bad: true, disabled: mine, run: () => void deleteFlow(f.name) }]);
  return (
    <div className="card" onContextMenu={e => { e.preventDefault(); menu({ x: e.clientX, y: e.clientY }); }}>
      <button type="button" className="open" onClick={() => void openFlow(f.name)}><span className="tile violet"><Workflow /></span><span className="what"><b>{f.name}</b><span>{f.description || t(`${f.steps} ${f.steps === 1 ? 'Aktion' : 'Aktionen'}`, `${f.steps} ${f.steps === 1 ? 'action' : 'actions'}`)} · {ago(f.modified)}</span></span></button>
      {mine ? <IconButton icon={Square} label={t('Stoppen', 'Stop')} onClick={() => void stop()} /> : <IconButton icon={run ? Pause : Play} label={t('Starten', 'Run')} disabled={!!run} onClick={() => void start({}, f.name)} />}
      <IconButton icon={Ellipsis} label={t('Mehr', 'More')} onClick={e => menu(e.currentTarget)} />
    </div>
  );
}
export function Home() {
  const flows = useStore(s => s.flows), home = useStore(s => s.home), [q, setQ] = useState('');
  const hits = useMemo(() => search(q, flows, f => f.name, f => f.description), [q, flows]);
  return (
    <div className="page"><header className="hero"><h1>Flows</h1><div className="search"><Search /><input value={q} placeholder={t('Flow suchen', 'Search flows')} aria-label={t('Flow suchen', 'Search flows')} spellCheck={false} onChange={e => setQ(e.target.value)} /></div>
      <button type="button" className="primary" data-tour="new-flow" onClick={() => void createFlow()}><Plus />{t('Neuer Flow', 'New flow')}</button></header>
      {hits.map(f => <Card key={f.name} f={f} />)}
      {!flows.length && <div className="blank"><h2>{t('Noch kein Flow', 'No flows yet')}</h2><p>{t('Ein Flow erledigt wiederkehrende Klicks, Eingaben und Dateien für dich.', 'A flow takes care of repeated clicks, input and files for you.')}</p>
        <button type="button" className="second show" onClick={() => startTour('first')}><Compass />{t('Zeig mir, wie es geht', 'Show me how')}</button>
        {home.earlier > 0 && <button type="button" className="second" onClick={() => void ask<FlowInfo[]>('home.adopt').then(flows => flows && set({ flows }))}><CopyPlus />{t(`${home.earlier} ${home.earlier === 1 ? 'Flow' : 'Flows'} von diesem Computer übernehmen`, `Copy ${home.earlier} ${home.earlier === 1 ? 'flow' : 'flows'} from this computer`)}</button>}</div>}
      {!!flows.length && !hits.length && <p className="none">{t('Kein Flow passt zur Suche.', 'No flow matches.')}</p>}</div>
  );
}

function SecretForm({ name: n0 = '', user: u0 = '', done }: { name?: string; user?: string; done: (l: Cred[]) => void }) {
  const [name, setName] = useState(n0), [user, setUser] = useState(u0), [password, setPassword] = useState('');
  return <form className="form pad" data-tour="secret-form" onSubmit={async e => { e.preventDefault(); const l = await ask<Cred[]>('credential.set', { name, user, password }); if (l) { closePop(); done(l); } }}>
    <Field label="Name"><input autoFocus={!n0} required value={name} readOnly={!!n0} onChange={e => setName(e.target.value)} /></Field><Field label={t('Benutzername', 'User name')}><input value={user} autoComplete="off" onChange={e => setUser(e.target.value)} /></Field>
    <Field label={t('Kennwort', 'Password')}><input type="password" autoFocus={!!n0} placeholder={n0 && t('Leer lassen, um es zu behalten', 'Leave empty to keep it')} value={password} autoComplete="new-password" onChange={e => setPassword(e.target.value)} /></Field><button className="primary">{t('Sichern', 'Save')}</button></form>;
}
interface Cred { name: string; user: string }
function KeyForm({ has, done }: { has: boolean; done: (v: boolean) => void }) {
  const [key, setKey] = useState(''), save = async (k: string) => { const v = await ask<boolean>('ai.key', { key: k }); if (v !== undefined) { closePop(); done(v); } };
  return <form className="form pad" onSubmit={e => { e.preventDefault(); void save(key); }}><Field label={t('API-Schlüssel', 'API key')} hint={t('Wird mit deinem Windows-Konto verschlüsselt. Ohne Schlüssel gilt die Anmeldung aus „ant auth login“ oder ANTHROPIC_API_KEY.', 'Encrypted with your Windows account. Without a key the sign-in from "ant auth login" or ANTHROPIC_API_KEY is used.')}><input type="password" autoFocus required value={key} autoComplete="off" onChange={e => setKey(e.target.value)} /></Field>
    <button className="primary">{t('Sichern', 'Save')}</button>{has && <button type="button" className="text bad" onClick={() => void save('')}><Trash2 />{t('Schlüssel entfernen', 'Remove key')}</button>}</form>;
}
/** Outside the page, because the download goes on while the user looks at something else. */
const usePull = create<{ pct: number | null }>(() => ({ pct: null }));
on('ai.pull', (d: { percent: number }) => usePull.getState().pct !== null && usePull.setState({ pct: d.percent }));
/** Offers the model that suits the graphics card, until one is installed. */
function ModelAdvice({ models, reload }: { models: string[]; reload: () => void }) {
  const ai = useStore(x => x.settings.ai), [a, setA] = useState<{ model: string; size: number; vram: number } | null>(null), pct = usePull(s => s.pct), setPct = (pct: number | null) => usePull.setState({ pct });
  useEffect(() => { void ask<typeof a>('ai.advice').then(v => v && setA(v)); }, []);
  if (!a) return null;
  // A download takes minutes, so the settings are read when it is done and not when it began.
  const use = () => { const now = useStore.getState().settings.ai; if (now.provider === 'ollama') void setSettings({ ai: { ...now, model: a.model, stepwise: true } }); };
  const gb = a.size.toLocaleString(t('de', 'en'));
  if (pct !== null) return <div className="field line"><label role="status">{t('Lädt ', 'Loading ')}{a.model} · {pct} %</label><button type="button" className="second" onClick={() => void call('ai.stopPull')}>{t('Anhalten', 'Pause')}</button></div>;
  if (models.includes(a.model)) return ai.model === a.model ? null : <div className="field line"><label>{t('Passt zu diesem Computer: ', 'Fits this computer: ')}{a.model}</label><button type="button" className="second" onClick={use}>{t('Verwenden', 'Use')}</button></div>;
  return <div className="field line"><label><span>{t('Passt zu diesem Computer: ', 'Fits this computer: ')}{a.model}<small className="dim">{t(`Download ${gb} GB`, `Download ${gb} GB`)}</small></span></label><button type="button" className="second" onClick={() => { setPct(0); void call<boolean>('ai.pull', { model: a.model }).then(ok => { if (ok) { use(); reload(); } }, e => toast((e as Error).message, true)).finally(() => setPct(null)); }}>{t('Laden', 'Download')}</button></div>;
}
function AiPanel() {
  const ai = useStore(x => x.settings.ai), [models, setModels] = useState<string[] | null>(null), [has, setHas] = useState(false);
  const put = (p: Partial<Settings['ai']>) => void setSettings({ ai: { ...ai, ...p } });
  const load = () => void ask<string[]>('ai.models').then(l => setModels(l ?? []));
  useEffect(() => { if (ai.provider !== 'ollama') return; const id = setTimeout(load, 300); return () => clearTimeout(id); }, [ai.provider, ai.url]);
  useEffect(() => { if (ai.provider === 'claude') void ask<boolean>('ai.key').then(v => setHas(!!v)); }, [ai.provider]);
  return <section className="panel">
    <div className="field line"><label>{t('Modell läuft', 'Model runs')}</label><Segments tour="ai-provider" label={t('Assistent', 'Assistant')} value={ai.provider} set={provider => provider !== ai.provider && put({ provider, model: '' })} items={[['off', t('Aus', 'Off')], ['ollama', t('Auf diesem PC', 'On this PC')], ['claude', 'Claude']]} /></div>
    {ai.provider === 'ollama' && <><div className="field line"><label htmlFor="ai-url">{t('Adresse von Ollama', 'Ollama address')}</label><input id="ai-url" className="wide" value={ai.url} spellCheck={false} onChange={e => put({ url: e.target.value })} /></div>
      <div className="field line" data-tour="ai-model"><label htmlFor="ai-model">{t('Modell', 'Model')}</label><input id="ai-model" className="wide" list="ai-models" value={ai.model} spellCheck={false} placeholder={models?.[0] ?? 'gemma4:e4b'} onChange={e => put({ model: e.target.value })} /><datalist id="ai-models">{models?.map(m => <option key={m} value={m} />)}</datalist></div>
      {!!models && <ModelAdvice models={models} reload={load} />}
      <div className="field line"><label><span>{t('In kleinen Schritten arbeiten', 'Work in small steps')}<small className="dim">{t('Für kleine Modelle. Große Modelle bekommen sonst alles auf einmal.', 'For small models. Otherwise large models get everything at once.')}</small></span></label><Toggle on={ai.stepwise} set={stepwise => put({ stepwise })} label={t('In kleinen Schritten arbeiten', 'Work in small steps')} /></div>
      {models?.length === 0 && <p className="note">{t('Noch kein Modell gefunden. Installiere Ollama von ollama.com, danach lädst du hier ein Modell. Alles bleibt auf diesem Computer.', 'No model found yet. Install Ollama from ollama.com, then download a model here. Everything stays on this computer.')}</p>}</>}
    {ai.provider === 'claude' && <><div className="field line" data-tour="ai-key"><label>{t('API-Schlüssel', 'API key')}</label><button type="button" className="second" onClick={e => popAt(e.currentTarget, <KeyForm has={has} done={setHas} />, 320)}>{has ? t('Gesichert, ändern', 'Stored, change') : t('Hinterlegen', 'Add')}</button></div>
      <div className="field line"><label htmlFor="ai-model">{t('Modell', 'Model')}</label><input id="ai-model" className="wide" value={ai.model} spellCheck={false} placeholder="claude-opus-5-6" onChange={e => put({ model: e.target.value })} /></div>
      <p className="note">{t('Deine Beschreibung sowie Namen von Variablen und Elementen gehen an Anthropic, bei Fehlern auch die betroffene Aktion. Du siehst den Text vor jedem Senden. Anthropic bewahrt Anfragen an dieses Modell 30 Tage auf, und die Nutzung kostet Geld. Lehnt das Modell ab, kann ein anderes Claude-Modell antworten.', 'Your description and the names of variables and elements go to Anthropic, for errors also the failed action. You see the text before anything is sent. Anthropic keeps requests to this model for 30 days, and usage costs money. If the model declines, another Claude model may answer.')}</p></>}
  </section>;
}
export function SettingsPage() {
  const s = useStore(x => x.settings), home = useStore(x => x.home), version = useStore(x => x.version), [creds, setCreds] = useState<Cred[]>([]), [auto, setAuto] = useState(false);
  useEffect(() => { void ask<boolean>('autostart').then(v => setAuto(!!v)); }, []);
  useEffect(() => { void ask<Cred[]>('credentials').then(l => l && setCreds(l)); }, []);
  const put = (p: Partial<Settings>) => void setSettings(p);
  return (
    <div className="page narrow"><header className="hero"><h1>{t('Einstellungen', 'Settings')}</h1></header>
      <section className="panel">
        <div className="field line"><label>{t('Sprache', 'Language')}</label><Segments label={t('Sprache', 'Language')} value={s.language} set={v => put({ language: v })} items={[['de', 'Deutsch'], ['en', 'English']]} /></div>
        <div className="field line"><label>{t('Design', 'Appearance')}</label><Segments label={t('Design', 'Appearance')} value={s.theme} set={v => put({ theme: v })} items={[['system', t('Wie Windows', 'Windows')], ['light', t('Hell', 'Light')], ['dark', t('Dunkel', 'Dark')]]} /></div>
        <div className="field line"><label htmlFor="delay">{t('Pause zwischen Aktionen (ms)', 'Delay between actions (ms)')}</label><input id="delay" type="number" min={0} max={10000} step={50} value={s.stepDelayMs} onChange={e => put({ stepDelayMs: Math.max(0, Math.min(10000, +e.target.value || 0)) })} /></div>
        <div className="field line"><label>{t('Beim Schließen im Infobereich weiterlaufen, solange Auslöser aktiv oder Agenten verbunden sind', 'Keep running in the tray after closing while triggers are active or agents are connected')}</label><Toggle on={s.keepInTray} set={v => put({ keepInTray: v })} label={t('Im Infobereich weiterlaufen', 'Keep running in the tray')} /></div>
        <div className="field line"><label>{t('Mit Windows starten', 'Start with Windows')}</label><Toggle on={auto} set={on => void ask<boolean>('autostart', { on }).then(v => v !== undefined && setAuto(v))} label={t('Mit Windows starten', 'Start with Windows')} /></div>
        <div className="field line"><label><span>{t('Deine Daten', 'Your data')}<small className="dim">{home.data}{home.portable && t(' (wandert mit der EXE mit)', ' (moves along with the EXE)')}</small></span></label><button type="button" className="second" onClick={() => void ask('home.open')}>{t('Öffnen', 'Open')}</button></div>
      </section>
      <header className="tight"><h2>{t('Assistent', 'Assistant')}</h2></header><AiPanel />
      <header className="tight"><h2>{t('Agenten', 'Agents')}</h2></header><AgentsPanel />
      <header className="tight"><h2>{t('Zugangsdaten', 'Credentials')}</h2><IconButton tour="secret-add" icon={Plus} label={t('Hinzufügen', 'Add')} onClick={e => popAt(e.currentTarget, <SecretForm done={setCreds} />, 280)} /></header>
      <section className="panel">{creds.map(c => <div className="card flat" key={c.name} data-tour="secret"><button type="button" className="open" onClick={e => popAt(e.currentTarget, <SecretForm name={c.name} user={c.user} done={setCreds} />, 280)}><span className="tile gray"><KeyRound /></span><span className="what"><b>{c.name}</b><span>{c.user}</span></span></button><IconButton icon={Trash2} label={t('Löschen', 'Delete')} onClick={e => menuAt(e.currentTarget, [{ label: t(`„${c.name}“ endgültig löschen`, `Delete "${c.name}" permanently`), icon: Trash2, bad: true, run: () => void ask<Cred[]>('credential.delete', { name: c.name }).then(l => l && setCreds(l)) }])} /></div>)}
        {!creds.length && <p className="none">{t('Kennwörter liegen verschlüsselt auf diesem Computer, nie im Flow.', 'Passwords are stored encrypted on this computer, never in a flow.')}</p>}</section>
      <p className="hint center">AblaufPilot {version} · <button type="button" className="link" onClick={() => void ask('licences')}>{t('Lizenzhinweise', 'Licence notices')}</button></p></div>
  );
}
export function Shell({ children }: { children: React.ReactNode }) {
  const view = useStore(s => s.view);
  const nav = (id: typeof view, I: typeof Workflow, text: string) => <button type="button" data-tour={'nav-' + id} aria-current={view === id ? 'page' : undefined} onClick={() => set({ view: id })}><I />{text}</button>;
  return <div className="shell"><nav>{nav('flows', Workflow, 'Flows')}{nav('triggers', CalendarClock, t('Auslöser', 'Triggers'))}{nav('history', History, t('Verlauf', 'History'))}{nav('settings', Settings2, t('Einstellungen', 'Settings'))}<span className="grow" /><button type="button" data-tour="assistant" title={t('Strg+I', 'Ctrl+I')} onClick={() => openAssistant()}><Sparkles />{t('Assistent', 'Assistant')}</button><button type="button" data-tour="help" title="F1" onClick={() => void openHelp()}><CircleHelp />{t('Hilfe', 'Help')}</button></nav><div className="content">{children}</div><AssistantPanel /></div>;
}
