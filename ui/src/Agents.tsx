import { Check, Copy, Trash2, Workflow, AppWindow } from 'lucide-react';
import { useEffect, useState } from 'react';
import { ask, setSettings, t, useStore } from './store';
import { ago } from './Home';
import type { Settings } from './types';
import { IconButton, Segments, Toggle } from './ui';

interface Kept { flow: string; hash: string; agent: string; at: string }
interface Info { exe: string; connected: number; approvals: Kept[] }
type Who = 'claude' | 'codex' | 'hermes' | 'other';

/** Ready to paste. The path is the one of the running program. */
export function setup(who: Who, exe: string): string {
  if (who === 'claude') return 'claude mcp add --scope user ablaufpilot -- "' + exe + '" mcp';
  if (who === 'codex') return 'codex mcp add ablaufpilot -- "' + exe + '" mcp';
  if (who === 'hermes') return "mcp_servers:\n  ablaufpilot:\n    command: '" + exe.replaceAll("'", "''") + "'\n    args: ['mcp']";
  return JSON.stringify({ mcpServers: { ablaufpilot: { command: exe, args: ['mcp'] } } }, null, 2);
}

function Setup({ exe }: { exe: string }) {
  const [who, setWho] = useState<Who>('claude'), [done, setDone] = useState(false), text = setup(who, exe);
  const where = { claude: t('In einem Terminal ausführen, danach Claude Code neu starten.', 'Run in a terminal, then restart Claude Code.'), codex: t('In einem Terminal ausführen, danach Codex neu starten.', 'Run in a terminal, then restart Codex.'), hermes: t('In die Datei config.yaml von Hermes einfügen, danach Hermes neu starten.', 'Add to the config.yaml of Hermes, then restart Hermes.'), other: t('Für jedes Programm, das MCP-Server über stdio startet.', 'For any program that starts MCP servers over stdio.') }[who];
  return <div className="setup" data-tour="agents-setup">
    <Segments label={t('Agent', 'Agent')} value={who} set={w => { setWho(w); setDone(false); }} items={[['claude', 'Claude Code'], ['codex', 'Codex'], ['hermes', 'Hermes'], ['other', t('Andere', 'Other')]]} />
    <div className="snippet"><pre>{text}</pre><IconButton icon={done ? Check : Copy} label={done ? t('Kopiert', 'Copied') : t('Kopieren', 'Copy')} onClick={() => void navigator.clipboard.writeText(text).then(() => { setDone(true); setTimeout(() => setDone(false), 1600); })} /></div>
    <p className="note">{where} {t('Verschiebst du AblaufPilot, richte den Agenten mit dem neuen Pfad noch einmal ein.', 'If you move AblaufPilot, set the agent up again with the new path.')}</p>
  </div>;
}

export function AgentsPanel() {
  const a = useStore(s => s.settings.agents), requests = useStore(s => s.requests), [info, setInfo] = useState<Info | null>(null);
  useEffect(() => {
    const load = () => void ask<Info>('agent.info').then(i => i && setInfo(i));
    load();
    const id = setInterval(load, 4000);
    return () => clearInterval(id);
  }, [requests]);
  const put = (p: Partial<Settings['agents']>) => void setSettings({ agents: { ...a, ...p } });
  return <section className="panel">
    <div className="field line"><label>{t('KI-Agenten dürfen AblaufPilot bedienen', 'AI agents may use AblaufPilot')}{a.enabled && !!info?.connected && <small className="live">{info.connected === 1 ? t('1 verbunden', '1 connected') : info.connected + t(' verbunden', ' connected')}</small>}</label><Toggle on={a.enabled} set={enabled => put({ enabled })} tour="agents-on" label={t('Zugriff für Agenten', 'Access for agents')} /></div>
    {!a.enabled && <p className="note">{t('Programme wie Claude Code, Codex oder Hermes können dann Flows für dich bauen, prüfen und ausführen. Was ein Agent dabei liest, geht an seinen Anbieter.', 'Programs such as Claude Code, Codex or Hermes can then build, check and run flows for you. What an agent reads goes to its provider.')}</p>}
    {a.enabled && <>
      <div className="field line"><label>{t('Flows starten und Auslöser setzen', 'Run flows and set triggers')}</label><Segments tour="agents-level" label={t('Rechte', 'Permissions')} value={a.level} set={level => put({ level })} items={[['build', t('Nie', 'Never')], ['ask', t('Fragen', 'Ask')], ['free', t('Frei', 'Free')]]} /></div>
      <p className="note">{{ build: t('Agenten bauen und prüfen Flows, starten kannst nur du.', 'Agents build and check flows, only you can run them.'), ask: t('Agenten bauen frei. Vor jedem Start siehst du, was der Flow tut, und entscheidest.', 'Agents build freely. Before each run you see what the flow does and decide.'), free: t('Agenten starten Flows ohne Rückfrage, auch solche, die Dateien löschen oder Programme starten.', 'Agents run flows without asking, including ones that delete files or start programs.') }[a.level]} {t('Von Zugangsdaten sehen sie nur die Namen. Ein Agent mit eigenem Zugriff auf die Kommandozeile kann Flows auch an AblaufPilot vorbei starten.', 'Of credentials they only see the names. An agent with its own access to the command line can also run flows without AblaufPilot asking.')}</p>
      {info && <Setup exe={info.exe} />}
      {!!info?.approvals.length && <><h4>{t('Immer erlaubt', 'Always allowed')}</h4>{info.approvals.map(k => <div className="card flat" key={k.hash}><span className="open"><span className="tile gray">{k.hash.startsWith('look:') ? <AppWindow /> : <Workflow />}</span><span className="what"><b>{k.flow}</b><span>{k.hash.startsWith('look:') ? t('Bedienelemente ansehen', 'See controls') : t('Starten, solange der Inhalt gleich bleibt', 'Run while the content stays the same')} · {k.agent} · {ago(k.at)}</span></span></span><IconButton icon={Trash2} label={t('Erlaubnis zurücknehmen', 'Withdraw permission')} onClick={() => void ask<Kept[]>('agent.forget', { hash: k.hash }).then(l => l && setInfo({ ...info, approvals: l }))} /></div>)}</>}
    </>}
  </section>;
}
