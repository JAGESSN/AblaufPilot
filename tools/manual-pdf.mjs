// Erzeugt die fertigen Handbuecher in docs/handbuch ueber "Als PDF speichern" im Programm selbst.
//   node tools/manual-pdf.mjs
// Startet dafuer eine eigene Instanz mit leerem Datenordner; die eigenen Flows bleiben unberuehrt.
import { execSync, spawn } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

const root = resolve(import.meta.dirname, '..'), port = 9351;
const wait = ms => new Promise(r => setTimeout(r, ms));
const BOOKS = [
  { lang: 'de', file: 'AblaufPilot-Handbuch.pdf', command: 'Handbuch als PDF', done: /gespeichert/ },
  { lang: 'en', file: 'AblaufPilot-Manual.pdf', command: 'Save the manual as a PDF', done: /is saved/ },
];

execSync('npm --prefix ui run build', { cwd: root, stdio: 'inherit' });
execSync('dotnet build src/AblaufPilot.App -c Release --nologo -v q', { cwd: root, stdio: 'inherit' });
const exe = join(root, 'src/AblaufPilot.App/bin/Release/net10.0-windows10.0.19041.0/AblaufPilot.exe');

async function until(what, test, seconds = 60) {
  for (let i = 0; i < seconds * 4; i++) { const r = await test(); if (r) return r; await wait(250); }
  throw new Error(what + ' kam nicht.');
}

for (const { lang, file, command, done } of BOOKS) {
  const target = join(root, 'docs/handbuch', file), home = mkdtempSync(join(tmpdir(), 'ablaufpilot-handbuch-'));
  mkdirSync(home, { recursive: true });
  writeFileSync(join(home, 'settings.json'), JSON.stringify({ language: lang, updates: { mode: 'off', skipped: '' } }));
  const app = spawn(exe, [], { env: { ...process.env, ABLAUFPILOT_HOME: home, ABLAUFPILOT_DEBUG_PORT: String(port) } });
  let ws;
  try {
    const page = await until('Das Fenster', async () => {
      try { return (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find(x => x.type === 'page' && x.url.includes('ablaufpilot')); } catch { return null; }
    });
    ws = new WebSocket(page.webSocketDebuggerUrl);
    await new Promise((ok, no) => { ws.onopen = ok; ws.onerror = no; });
    let n = 0;
    const open = new Map();
    ws.onmessage = e => { const m = JSON.parse(e.data); open.get(m.id)?.(m); open.delete(m.id); };
    const send = (method, params = {}) => new Promise(r => { open.set(++n, r); ws.send(JSON.stringify({ id: n, method, params })); });
    const ev = async expression => (await send('Runtime.evaluate', { expression, returnByValue: true })).result.result.value;
    const key = async (key, code, modifiers = 0) => {
      for (const type of ['rawKeyDown', 'keyUp']) await send('Input.dispatchKeyEvent', { type, key, code: key, windowsVirtualKeyCode: code, modifiers });
    };
    await until('Die Oberflaeche', () => ev("!!document.querySelector('.shell')"));
    // Das Fenster fuer den Speicherort beantwortet das Skript.
    await ev(`(() => { const w = chrome.webview, post = w.postMessage.bind(w); w.postMessage = m => m.method === 'pickPath' ? setTimeout(() => w.dispatchEvent(new MessageEvent('message', { data: { id: m.id, result: ${JSON.stringify(target)} } }))) : post(m); })()`);
    // Kurz nach dem Start hoert die Oberflaeche noch nicht auf Tasten.
    await until('Die Befehlsliste', async () => {
      await key('k', 75, 2);
      await wait(750);
      return ev("!!document.querySelector('.palette')");
    });
    await send('Input.insertText', { text: command });
    await wait(400);
    await key('Enter', 13);
    await until('Das PDF', async () => done.test(await ev("document.querySelector('.toasts')?.innerText ?? ''")));
    if (!existsSync(target)) throw new Error(target + ' fehlt.');
    console.log(target);
  } finally {
    ws?.close();
    app.kill();
    await new Promise(r => app.exitCode !== null || app.signalCode ? r() : app.once('exit', r));
    await wait(1500);
    rmSync(home, { recursive: true, force: true, maxRetries: 10, retryDelay: 500 });
  }
}
