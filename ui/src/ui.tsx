import { AnimatePresence, animate, motion, useMotionValue, useReducedMotion } from 'motion/react';
import * as I from 'lucide-react';
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { create } from 'zustand';
import type { ActionDef } from './types';
import { t, useStore } from './store';

const ICONS: Record<string, I.LucideIcon> = {
  globe: I.Globe, split: I.Split, repeat: I.Repeat, workflow: I.Workflow, 'message-square': I.MessageSquare, clipboard: I.Clipboard, 'file-text': I.FileText, 'scan-text': I.ScanText, sheet: I.Sheet,
  file: I.File, folder: I.Folder, archive: I.Archive, mouse: I.Mouse, keyboard: I.Keyboard, terminal: I.Terminal, 'square-terminal': I.SquareTerminal, cpu: I.Cpu, 'server-cog': I.ServerCog, monitor: I.Monitor,
  type: I.Type, calendar: I.Calendar, lock: I.Lock, 'code-xml': I.CodeXml, 'app-window': I.AppWindow, 'mouse-pointer-click': I.MousePointerClick, variable: I.Variable, braces: I.Braces, list: I.List, table: I.Table, 'cloud-download': I.CloudDownload, building: I.Building2,
};
const TONE: Record<string, string> = {
  if: 'violet', loop: 'violet', flow: 'violet', var: 'blue', json: 'blue', list: 'blue', table: 'blue', text: 'blue', date: 'blue', crypto: 'blue', xml: 'blue',
  file: 'amber', folder: 'amber', zip: 'amber', excel: 'green', pdf: 'red', ocr: 'red', browser: 'teal', http: 'teal', window: 'pink', ui: 'pink', mouse: 'pink', keys: 'pink', image: 'pink', dialog: 'orange', clipboard: 'orange', sap: 'blue', fiori: 'blue',
};
export function GroupIcon({ group, small, own }: { group: string; small?: boolean; own?: I.LucideIcon }) {
  const g = useStore(s => s.groups.find(x => x.id === group));
  const C = own ?? ICONS[g?.icon ?? ''] ?? I.Box;
  return <span className={'tile ' + (TONE[group] ?? 'gray') + (small ? ' small' : '')}><C strokeWidth={2} /></span>;
}
/** Flow control mixes very different things, so these get their own picture. */
const OWN: Record<string, I.LucideIcon> = {
  'flow.wait': I.Clock, 'flow.comment': I.MessageSquareText, 'flow.region': I.SquareDashed, 'flow.label': I.Tag, 'flow.goto': I.CornerDownRight, 'flow.onError': I.ShieldAlert, 'flow.throw': I.OctagonAlert, 'flow.lastError': I.ShieldQuestionMark,
  'flow.stop': I.CircleStop, 'flow.log': I.ScrollText, 'flow.credential': I.KeyRound, 'loop.exit': I.LogOut, 'loop.next': I.SkipForward,
};
export const ActionIcon = ({ def, small }: { def?: ActionDef; small?: boolean }) => def ? <GroupIcon group={def.group} small={small} own={OWN[def.id]} /> : <span className={'tile red' + (small ? ' small' : '')}><I.CircleHelp /></span>;

export function IconButton({ icon: C, label, keys, onClick, active, disabled, tone, className = '', tour }: { icon: I.LucideIcon; tour?: string; label: string; keys?: string; onClick: (e: React.MouseEvent<HTMLButtonElement>) => void; active?: boolean; disabled?: boolean; tone?: string; className?: string }) {
  return <button type="button" className={'icon ' + className + (active ? ' active' : '') + (tone ? ' ' + tone : '')} title={keys ? `${label} (${keys})` : label} aria-label={label} aria-pressed={active} disabled={disabled} data-tour={tour} onClick={onClick}><C /></button>;
}
/** A number field that keeps what is being typed, also when it is empty or half written like "1." on the way to "1.5". Whole numbers only, unless the step has a fraction: the program cannot store 2.5 where it counts. */
export function Num({ value, set, max = Infinity, ...rest }: { value: number; set: (v: number) => void; max?: number; id?: string; step?: number; disabled?: boolean; 'aria-label'?: string }) {
  // Only as long as the value is the one that was typed: undo or another change outside counts more.
  const [own, setOwn] = useState<{ text: string; is: number } | null>(null);
  return <input type="number" min={0} max={max < Infinity ? max : undefined} {...rest} value={own?.is === value ? own.text : value} onBlur={() => setOwn(null)} onChange={e => {
    const half = e.target.validity.badInput, n = +e.target.value || 0, is = half ? value : Math.max(0, Math.min(max, Number.isInteger(rest.step ?? 1) ? Math.round(n) : n));
    setOwn({ text: e.target.value, is });
    if (!half) set(is);
  }} />;
}
export function Toggle({ on, set, label, tour }: { on: boolean; set: (v: boolean) => void; label: string; tour?: string }) {
  return <button type="button" role="switch" aria-checked={on} aria-label={label} data-tour={tour} className="toggle" onClick={() => set(!on)}><i /></button>;
}
export function Segments<T extends string>({ value, set, items, label, tour }: { tour?: string; value: T; set: (v: T) => void; items: [T, ReactNode][]; label: string }) {
  const at = items.findIndex(i => i[0] === value);
  return (
    <div className="segments" role="radiogroup" data-tour={tour} aria-label={label} style={{ '--n': items.length, '--at': at } as React.CSSProperties}>
      <i />
      {items.map(([v, c]) => <button key={v} type="button" role="radio" aria-checked={v === value} onPointerDown={() => set(v)} onClick={() => set(v)}>{c}</button>)}
    </div>
  );
}

// ---- popover: grows out of the thing that opened it
export interface MenuItem { label: string; icon?: I.LucideIcon; keys?: string; run: () => void; bad?: boolean; disabled?: boolean; tour?: string }
interface Pop { key: number; x: number; y: number; up: number; w?: number; body: ReactNode }
const usePop = create<{ pop: Pop | null }>(() => ({ pop: null }));
let popKey = 0;
/** Where the keyboard was before. Taken when opening, because a menu takes the focus at once. */
let back: HTMLElement | null = null;
/** Closed with Esc: what was typed and not taken over yet is not wanted. */
export let dropped = false;
export const closePop = () => usePop.setState({ pop: null });
export function popAt(at: { x: number; y: number } | HTMLElement, body: ReactNode, w?: number) {
  const r = at instanceof HTMLElement ? at.getBoundingClientRect() : null, now = document.activeElement as HTMLElement | null;
  if (!now?.closest('.pop')) back = now;
  dropped = false;
  usePop.setState({ pop: { key: ++popKey, body, w, ...(r ? { x: r.left, y: r.bottom + 6, up: r.top - 6 } : { x: (at as any).x, y: (at as any).y, up: (at as any).y }) } });
}
export const menuAt = (at: { x: number; y: number } | HTMLElement, items: (MenuItem | null)[], tour?: string) => popAt(at, <Menu items={items} tour={tour} />);

function Menu({ items, tour }: { items: (MenuItem | null)[]; tour?: string }) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => { ref.current?.focus(); }, []);
  const go = (d: number) => {
    const b = [...ref.current!.querySelectorAll<HTMLButtonElement>('button:not(:disabled)')], i = b.indexOf(document.activeElement as HTMLButtonElement);
    b[(i + d + b.length + (i < 0 && d < 0 ? 1 : 0)) % b.length]?.focus();
  };
  return (
    <div className="menu" role="menu" data-tour={tour} tabIndex={-1} ref={ref} onKeyDown={e => { if (e.key === 'ArrowDown') { e.preventDefault(); go(1); } else if (e.key === 'ArrowUp') { e.preventDefault(); go(-1); } }}>
      {items.map((m, i) => m ? (
        <button key={i} role="menuitem" type="button" disabled={m.disabled} data-tour={m.tour} className={m.bad ? 'bad' : ''} onClick={() => { closePop(); m.run(); }}>
          {m.icon ? <m.icon /> : <span />}<span>{m.label}</span>{m.keys && <kbd>{m.keys}</kbd>}
        </button>
      ) : <hr key={i} />)}
    </div>
  );
}
export function PopLayer() {
  const { pop } = usePop();
  useEffect(() => {
    if (!pop) { const at = document.activeElement; if (back?.isConnected && (at === document.body || at?.closest('.pop'))) back.focus(); back = null; return; }
    const down = (e: PointerEvent) => { if (!(e.target as HTMLElement).closest('.pop, .tour')) closePop(); };
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') { e.stopPropagation(); dropped = true; closePop(); } };
    // A form stays, because the user may be fetching a value from another program.
    const away = () => { if (!document.querySelector('.pop .form')) closePop(); };
    window.addEventListener('pointerdown', down, true); window.addEventListener('keydown', key, true); window.addEventListener('blur', away);
    return () => { window.removeEventListener('pointerdown', down, true); window.removeEventListener('keydown', key, true); window.removeEventListener('blur', away); };
  }, [pop]);
  return createPortal(<AnimatePresence>{pop && <PopBox key={pop.key} pop={pop} />}</AnimatePresence>, document.body);
}
function PopBox({ pop }: { pop: Pop }) {
  const ref = useRef<HTMLDivElement>(null), calm = useReducedMotion();
  const [at, setAt] = useState<{ left: number; top: number; origin: string } | null>(null);
  useLayoutEffect(() => {
    const b = ref.current!;
    let up: boolean | undefined, h = 0;
    const lay = () => {
      // Getting smaller moves nothing: a search field stays under the eyes while its list shrinks.
      const w = b.offsetWidth; h = Math.max(h, b.offsetHeight);
      if (h) up ??= pop.y + h > innerHeight - 8 && pop.up - h > 8;
      const left = Math.max(8, Math.min(pop.x, innerWidth - w - 8)), top = Math.max(8, up ? pop.up - h : Math.min(pop.y, innerHeight - h - 8));
      setAt({ left, top, origin: `${pop.x - left + 12}px ${up ? 'bottom' : 'top'}` });
    };
    lay();
    // A list that is still loading or another choice in a form makes it taller.
    const size = new ResizeObserver(lay);
    size.observe(b);
    return () => size.disconnect();
  }, []);
  const small = calm ? { opacity: 0 } : { opacity: 0, scale: 0.92, filter: 'blur(4px)' };
  return <motion.div ref={ref} className="pop" style={{ left: at?.left ?? 0, top: at?.top ?? 0, transformOrigin: at?.origin, width: pop.w }} initial={small} animate={at ? { opacity: 1, scale: 1, filter: 'blur(0px)' } : small} exit={small} transition={{ type: 'spring', bounce: 0, duration: 0.25 }}>{pop.body}</motion.div>;
}

/** Edge of a side panel: follows the hand 1:1, resists beyond the limits and springs back. */
export function Splitter({ side, id, min, max, def }: { side: 'left' | 'right' | 'top'; id: string; min: number; max: number; def: number }) {
  const size = useMotionValue(Number(localStorage.getItem('size:' + id)) || def);
  useEffect(() => {
    const put = (v: number) => document.documentElement.style.setProperty('--' + id, v + 'px');
    put(size.get());
    return size.on('change', put);
  }, []);
  const clamp = (v: number) => Math.max(min, Math.min(max, v));
  const soft = (v: number) => { const c = clamp(v), o = v - c; return c + (o * 200 * 0.55) / (200 + 0.55 * Math.abs(o)); };
  const store = (v: number) => localStorage.setItem('size:' + id, String(Math.round(v)));
  return <div className={'splitter ' + side} role="separator" tabIndex={0} aria-orientation={side === 'top' ? 'horizontal' : 'vertical'} aria-label={side === 'left' ? t('Breite der Aktionsliste', 'Width of the action list') : side === 'right' ? t('Breite der Einstellungen', 'Width of the settings') : t('Höhe des unteren Bereichs', 'Height of the lower area')}
    onKeyDown={e => { const d = { ArrowLeft: -16, ArrowRight: 16, ArrowUp: 16, ArrowDown: -16 }[e.key]; if (!d) return; e.preventDefault(); const v = clamp(size.get() + (side === 'right' ? -d : d)); size.jump(v); store(v); }}
    onDoubleClick={() => { animate(size, def, { type: 'spring', bounce: 0, duration: 0.35 }); store(def); }}
    onPointerDown={e => {
      const el = e.currentTarget, from = side === 'top' ? e.clientY : e.clientX, s0 = size.get();
      size.stop(); el.setPointerCapture(e.pointerId); el.classList.add('held');
      const mv = (ev: PointerEvent) => size.set(soft(s0 + (side === 'left' ? ev.clientX - from : side === 'right' ? from - ev.clientX : from - ev.clientY)));
      const up = () => { el.removeEventListener('pointermove', mv); el.classList.remove('held'); const v = clamp(size.get()); store(v); if (v !== size.get()) animate(size, v, { type: 'spring', bounce: 0, duration: 0.35, velocity: size.getVelocity() }); };
      el.addEventListener('pointermove', mv); el.addEventListener('lostpointercapture', up, { once: true });
    }} />;
}
