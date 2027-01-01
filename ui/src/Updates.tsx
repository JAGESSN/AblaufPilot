import { ago } from './Home';
import { ask, setSettings, t, useStore } from './store';
import { Toggle } from './ui';

const later = (skipped: string) => void setSettings({ updates: { ...useStore.getState().settings.updates, skipped } });
const look = () => void ask('update.check');
const answer = async (mode: 'on' | 'off') => { await setSettings({ updates: { ...useStore.getState().settings.updates, mode } }); if (mode === 'on') look(); };

/** The new version, from the notice to the restart. hide: offers to put the notice away */
function News({ hide }: { hide?: boolean }) {
  const u = useStore(s => s.update), busy = useStore(s => !!s.run), v = 'AblaufPilot ' + u.version;
  const row = (title: string, text: string, buttons?: React.ReactNode) => <div className="field line"><label role="status"><span>{title}<small className="dim">{text}</small></span></label>{buttons}</div>;
  if (u.stage === 'loading') return row(t(`${v} wird geladen`, `Downloading ${v}`) + ` · ${u.percent} %`, t('Du kannst weiterarbeiten. Danach startet AblaufPilot neu.', 'You can keep working. AblaufPilot restarts afterwards.'), <button type="button" className="second" onClick={() => void ask('update.cancel')}>{t('Abbrechen', 'Cancel')}</button>);
  if (u.stage === 'restarting') return row(t('AblaufPilot startet neu', 'AblaufPilot is restarting'), t('Das Fenster ist gleich wieder da.', 'The window will be back in a moment.'));
  if (u.stage === 'ready') return row(t(`${v} liegt bereit`, `${v} is ready`), busy ? t('Sobald der Flow fertig ist, kannst du neu starten.', 'You can restart once the flow has finished.') : t('Nach dem Neustart arbeitest du mit der neuen Version.', 'After the restart you work with the new version.'), <button type="button" className="primary" disabled={busy} onClick={() => void ask('update.restart')}>{t('Neu starten', 'Restart')}</button>);
  return row(t(`${v} ist da`, `${v} is available`), u.locked ? t('In diesen Ordner darf AblaufPilot nicht schreiben. Lade die neue EXE selbst herunter.', 'AblaufPilot may not write to this folder. Download the new EXE yourself.') : t('Wird geladen und geprüft, dann startet AblaufPilot neu.', 'It is downloaded and checked, then AblaufPilot restarts.'), <>
    {!u.locked && <button type="button" className="text" onClick={() => void ask('update.page')}>{t('Was ist neu', 'What’s new')}</button>}
    {hide && <button type="button" className="second" onClick={() => later(u.version!)}>{t('Später', 'Later')}</button>}
    {u.locked ? <button type="button" className="primary" onClick={() => void ask('update.page')}>{t('Zur Downloadseite', 'Go to download page')}</button> : <button type="button" className="primary" onClick={() => void ask('update.install')}>{t('Installieren', 'Install')}</button>}</>);
}
/** Above the flows: the question that comes once, then only what is new. */
export function UpdateNotice() {
  const u = useStore(s => s.update), { mode, skipped } = useStore(s => s.settings.updates);
  if (!u.can) return null;
  if (u.version && (u.stage !== 'found' || u.version !== skipped)) return u.stage === 'checking' ? null : <section className="panel update"><News hide /></section>;
  return mode !== 'unasked' ? null : <section className="panel update"><div className="field line"><label><span>{t('Soll AblaufPilot einmal am Tag nach neuen Versionen sehen?', 'Should AblaufPilot look for new versions once a day?')}<small className="dim">{t('Dabei erfährt GitHub deine IP-Adresse.', 'GitHub learns your IP address when it does.')}</small></span></label>
    <button type="button" className="second" onClick={() => void answer('off')}>{t('Nein', 'No')}</button><button type="button" className="primary" onClick={() => void answer('on')}>{t('Ja', 'Yes')}</button></div></section>;
}
export function UpdatePanel() {
  const u = useStore(s => s.update), version = useStore(s => s.version), { mode } = useStore(s => s.settings.updates), busy = u.stage === 'checking';
  if (!u.can) return null;
  const last = u.checked && ago(u.checked);
  return <><header className="tight"><h2>Updates</h2></header><section className="panel">
    <div className="field line"><label><span>{t('Täglich nach Updates sehen', 'Look for updates every day')}<small className="dim">{t('Dabei erfährt GitHub deine IP-Adresse.', 'GitHub learns your IP address when it does.')}</small></span></label><Toggle on={mode === 'on'} set={on => void answer(on ? 'on' : 'off')} label={t('Täglich nach Updates sehen', 'Look for updates every day')} /></div>
    {u.version && !busy ? <News /> : <div className="field line"><label role="status"><span>{busy ? t('Sucht …', 'Looking …') : last ? t('Du hast die neueste Version', 'You have the latest version') : 'AblaufPilot ' + version}<small className="dim">{last ? t(`Zuletzt gesucht: ${last}`, `Last looked: ${last}`) : t('Noch nicht gesucht', 'Not looked yet')}</small></span></label><button type="button" className="second" disabled={busy} onClick={look}>{t('Jetzt suchen', 'Look now')}</button></div>}
  </section></>;
}
