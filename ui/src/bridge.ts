// Talks to the C# host. Requests are {id, method, args}, answers {id, result | error}, events {event, data}.
interface Host { postMessage(m: unknown): void; addEventListener(t: 'message', f: (e: { data: any }) => void): void }
const host: Host | undefined = (window as any).chrome?.webview;
const open = new Map<number, { ok: (v: any) => void; no: (e: Error) => void }>();
const listeners = new Map<string, Set<(d: any) => void>>();
let next = 1;

host?.addEventListener('message', ({ data }) => {
  if (data.event) { listeners.get(data.event)?.forEach(f => f(data.data)); return; }
  const p = open.get(data.id);
  open.delete(data.id);
  if (data.error !== undefined) p?.no(new Error(data.error)); else p?.ok(data.result);
});

export function call<T = void>(method: string, args: object = {}): Promise<T> {
  if (!host) return Promise.reject(new Error('AblaufPilot host missing'));
  return new Promise((ok, no) => { const id = next++; open.set(id, { ok, no }); host.postMessage({ id, method, args }); });
}
export function on(event: string, f: (d: any) => void) {
  const s = listeners.get(event) ?? new Set();
  listeners.set(event, s.add(f));
}
