import { call, on } from './bridge';
import { AgentsPanel } from './Agents';
import { CalendarClock, ChevronDown, CircleHelp, Compass, CopyPlus, FileClock, Ellipsis, FolderOpen, History, KeyRound, Play, Plus, Search, Settings2, Sparkles, Square, Trash2, Workflow } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { create } from 'zustand';
import { search } from './search';
import { ask, createFlow, deleteFlow, duplicateFlow, openFlow, restoreVersion, setSettings, start, stop, t, takeModel, toast, toProvider, useStore, whereOf } from './store';
import type { FlowInfo, Settings } from './types';
import { Field } from './Inspector';
import { AssistantPanel, openAssistant } from './Assistant';
import { openHelp } from './Help';
import { startTour } from './Tour';
import { UpdateNotice, UpdatePanel } from './Updates';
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
      {mine ? <IconButton icon={Square} label={t('Stoppen', 'Stop')} onClick={() => void stop()} /> : <IconButton icon={Play} label={t('Starten', 'Run')} disabled={!!run} onClick={() => void start({}, f.name)} />}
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
      <UpdateNotice />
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
    <Field label="Name" id="sec-name"><input id="sec-name" autoFocus={!n0} required value={name} readOnly={!!n0} onChange={e => setName(e.target.value)} /></Field><Field label={t('Benutzername', 'User name')} id="sec-user"><input id="sec-user" value={user} autoComplete="off" onChange={e => setUser(e.target.value)} /></Field>
    <Field label={t('Kennwort', 'Password')} id="sec-pass"><input id="sec-pass" type="password" autoFocus={!!n0} placeholder={n0 && t('Leer lassen, um es zu behalten', 'Leave empty to keep it')} value={password} autoComplete="new-password" onChange={e => setPassword(e.target.value)} /></Field><button className="primary">{t('Sichern', 'Save')}</button></form>;
}
interface Cred { name: string; user: string }
function KeyForm({ provider, name, has, done }: { provider: string; name: string; has: boolean; done: (v: boolean) => void }) {
  const [key, setKey] = useState(''), save = async (k: string) => { const v = await ask<boolean>('ai.key', { provider, key: k }); if (v !== undefined) { closePop(); done(v); } };
  return <form className="form pad" onSubmit={e => { e.preventDefault(); void save(key); }}><Field label={name ? t('API-Schlüssel für ', 'API key for ') + name : t('API-Schlüssel', 'API key')} hint={<>{t('Wird mit deinem Windows-Konto verschlüsselt.', 'Encrypted with your Windows account.')} {provider === 'claude' && t('Ohne Schlüssel gilt die Anmeldung aus „ant auth login“ oder ANTHROPIC_API_KEY.', 'Without a key the sign-in from "ant auth login" or ANTHROPIC_API_KEY is used.')}{provider === 'own' && t('Er gilt nur für diesen Server.', 'It counts for this server only.')}</>} id="ai-secret"><input id="ai-secret" type="password" autoFocus required value={key} autoComplete="off" onChange={e => setKey(e.target.value)} /></Field>
    {provider !== 'own' && <button type="button" className="link" onClick={() => void ask('ai.page', { provider, page: 'key' })}>{t('Schlüssel im Browser erstellen', 'Create a key in the browser')}</button>}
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
  const gb = a.size.toLocaleString(t('de', 'en'));
  if (pct !== null) return <div className="field line"><label role="status">{t('Lädt ', 'Loading ')}{a.model} · {pct} %</label><button type="button" className="second" onClick={() => void call('ai.stopPull')}>{t('Anhalten', 'Pause')}</button></div>;
  if (models.includes(a.model)) return ai.model === a.model ? null : <div className="field line"><label>{t('Passt zu diesem Computer: ', 'Fits this computer: ')}{a.model}</label><button type="button" className="second" onClick={() => takeModel(a.model, ai)}>{t('Verwenden', 'Use')}</button></div>;
  return <div className="field line"><label><span>{t('Passt zu diesem Computer: ', 'Fits this computer: ')}{a.model}<small className="dim">{t(`Download ${gb} GB`, `Download ${gb} GB`)}</small></span></label><button type="button" className="second" onClick={() => { setPct(0); void call<boolean>('ai.pull', { model: a.model }).then(ok => { if (ok) { takeModel(a.model, ai); reload(); } }, e => toast((e as Error).message, true)).finally(() => setPct(null)); }}>{t('Laden', 'Download')}</button></div>;
}
function AiPanel() {
  const ai = useStore(x => x.settings.ai), providers = useStore(x => x.providers), [models, setModels] = useState<string[] | null>(null), [problem, setProblem] = useState(''), [has, setHas] = useState(false), [asked, setAsked] = useState(0);
  const put = (p: Partial<Settings['ai']>) => void setSettings({ ai: { ...ai, ...p } });
  const id = ai.provider, where = whereOf(id), service = providers.find(p => p.id === id), local = id === 'own' && /^https?:\/\/(localhost|127\.0\.0\.1|\[::1\])([:/]|$)/i.test(ai.ownUrl.trim());
  const url = id === 'ollama' ? ai.url : id === 'own' ? ai.ownUrl : '';
  // A short wait, so an address is not asked at every letter. An answer that comes too late belongs to another provider.
  useEffect(() => {
    let old = false; setModels(null); setProblem(''); setHas(false);
    const wait = setTimeout(async () => {
      if (id === 'off') return;
      const key = id === 'ollama' ? false : !!(await ask<boolean>('ai.key', { provider: id }));
      if (old) return;
      setHas(key);
      if (id === 'claude' || (service && !key) || (id === 'own' && !url.trim())) return;
      try { const l = await call<string[]>('ai.models'); if (!old) setModels(l); } catch (e) { if (!old) setProblem((e as Error).message); }
    }, 300);
    return () => { old = true; clearTimeout(wait); };
  }, [id, url, asked]);
  const again = () => setAsked(n => n + 1);
  const key = <div className="field line" data-tour="ai-key"><label>{t('API-Schlüssel', 'API key')}{id === 'own' && <small className="dim">{t('falls nötig', 'if needed')}</small>}</label><button type="button" className="second" onClick={e => popAt(e.currentTarget, <KeyForm provider={id} name={service?.name ?? ''} has={has} done={again} />, 320)}>{has ? t('Gesichert, ändern', 'Stored, change') : t('Hinterlegen', 'Add')}</button></div>;
  const model = (hint: string) => <div className="field line" data-tour="ai-model"><label htmlFor="ai-model">{t('Modell', 'Model')}</label><input id="ai-model" className="wide" list="ai-models" value={ai.model} spellCheck={false} placeholder={hint} onChange={e => put({ model: e.target.value })} /><datalist id="ai-models">{models?.map(m => <option key={m} value={m} />)}</datalist></div>;
  const steps = (on: boolean, set: (v: boolean) => void) => <div className="field line"><label><span>{t('In kleinen Schritten arbeiten', 'Work in small steps')}<small className="dim">{t('Für kleine Modelle. Große Modelle bekommen sonst alles auf einmal.', 'For small models. Otherwise large models get everything at once.')}</small></span></label><Toggle on={on} set={set} label={t('In kleinen Schritten arbeiten', 'Work in small steps')} /></div>;
  const sent = t('Deine Beschreibung sowie Namen von Variablen und Elementen gehen an ', 'Your description and the names of variables and elements go to '), seen = t(', bei Fehlern auch die betroffene Aktion, beim Ändern der Flow. Du siehst den Text vor jedem Senden.', ', for errors also the failed action, for changes the flow. You see the text before anything is sent.');
  return <section className="panel">
    <div className="field line where"><Segments tour="ai-provider" label={t('Wo das Modell läuft', 'Where the model runs')} value={where} set={w => w !== where && put(toProvider(ai, w === 'online' ? ai.online : w))} items={[['off', t('Aus', 'Off')], ['ollama', t('Auf diesem PC', 'On this PC')], ['online', t('Anbieter', 'Provider')], ['own', t('Eigene Adresse', 'Own address')]]} /></div>
    {id === 'ollama' && <><div className="field line"><label htmlFor="ai-url">{t('Adresse von Ollama', 'Ollama address')}</label><input id="ai-url" className="wide" value={ai.url} spellCheck={false} onChange={e => put({ url: e.target.value })} /></div>
      {model(models?.[0] ?? 'gemma4:e4b')}
      {!!models && <ModelAdvice models={models} reload={again} />}
      {steps(ai.stepwise, stepwise => put({ stepwise }))}
      {models?.length === 0 && <p className="note">{t('Noch kein Modell gefunden. Installiere Ollama von ollama.com, danach lädst du hier ein Modell. Alles bleibt auf diesem Computer.', 'No model found yet. Install Ollama from ollama.com, then download a model here. Everything stays on this computer.')}</p>}</>}
    {where === 'online' && <><div className="field line"><label htmlFor="ai-service">{t('Anbieter', 'Provider')}</label><div className="input select wide"><select id="ai-service" value={id} onChange={e => put(toProvider(ai, e.target.value))}>{!service && <option value={id} disabled>{id}</option>}{providers.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select><ChevronDown /></div></div>
      {key}{model(id === 'claude' ? 'claude-opus-5-6' : has ? t('Name eingeben oder auswählen', 'Type a name or choose') : t('Erst den Schlüssel hinterlegen', 'Add the key first'))}
      {problem && <p className="note bad" role="status">{problem}</p>}
      <p className="note">{sent}{id === 'claude' ? 'Anthropic' : service?.name ?? id}{seen} {id === 'claude' ? t('Anthropic bewahrt Anfragen an dieses Modell 30 Tage auf, und die Nutzung kostet Geld. Lehnt das Modell ab, kann ein anderes Claude-Modell antworten.', 'Anthropic keeps requests to this model for 30 days, and usage costs money. If the model declines, another Claude model may answer.')
        : id === 'openrouter' ? t('OpenRouter reicht sie an den Betreiber des Modells weiter. Manche speichern sie, das regelst du in deinem Konto dort. Je nach Modell kostet die Nutzung Geld.', 'OpenRouter passes them on to the operator of the model. Some store them, you control that in your account there. Depending on the model, usage costs money.')
        : t('Je nach Modell und Konto kostet die Nutzung Geld.', 'Depending on the model and account, usage costs money.')} {service && <button type="button" className="link" onClick={() => void ask('ai.page', { provider: id, page: 'terms' })}>{t('Datenschutz und Bedingungen', 'Privacy and terms')}</button>}</p></>}
    {id === 'own' && <><div className="field line"><label htmlFor="ai-own"><span>{t('Adresse', 'Address')}<small className="dim">{t('bis einschließlich /v1', 'up to and including /v1')}</small></span></label><input id="ai-own" className="wide" value={ai.ownUrl} spellCheck={false} placeholder="http://localhost:1234/v1" onChange={e => put({ ownUrl: e.target.value })} /></div>
      {key}{model(t('Name eingeben oder auswählen', 'Type a name or choose'))}
      {steps(ai.ownStepwise, ownStepwise => put({ ownStepwise }))}
      {problem && <p className="note bad" role="status">{problem}</p>}
      <p className="note">{local ? t('Diese Adresse liegt auf deinem PC. AblaufPilot sendet deshalb, ohne dir den Text vorher zu zeigen.', 'This address is on your PC, so AblaufPilot sends without showing you the text first.') : t('Für Programme und Dienste mit der Schnittstelle von OpenAI, zum Beispiel LM Studio, vLLM oder Azure OpenAI. ', 'For programs and services with the interface of OpenAI, for example LM Studio, vLLM or Azure OpenAI. ') + sent + t('diesen Server', 'this server') + seen}</p></>}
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
      <UpdatePanel />
      <p className="hint center">AblaufPilot {version} · <button type="button" className="link" onClick={() => void ask('licences')}>{t('Lizenzhinweise', 'Licence notices')}</button></p></div>
  );
}
export function Shell({ children }: { children: React.ReactNode }) {
  const view = useStore(s => s.view);
  const nav = (id: typeof view, I: typeof Workflow, text: string) => <button type="button" data-tour={'nav-' + id} aria-current={view === id ? 'page' : undefined} onClick={() => set({ view: id })}><I />{text}</button>;
  return <div className="shell"><nav>{nav('flows', Workflow, 'Flows')}{nav('triggers', CalendarClock, t('Auslöser', 'Triggers'))}{nav('history', History, t('Verlauf', 'History'))}{nav('settings', Settings2, t('Einstellungen', 'Settings'))}<span className="grow" /><button type="button" data-tour="assistant" title={t('Strg+I', 'Ctrl+I')} onClick={() => openAssistant()}><Sparkles />{t('Assistent', 'Assistant')}</button><button type="button" data-tour="help" title="F1" onClick={() => void openHelp()}><CircleHelp />{t('Hilfe', 'Help')}</button></nav><div className="content">{children}</div><AssistantPanel /></div>;
}
