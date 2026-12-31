import { AnimatePresence, animate, motion, useMotionValue, useReducedMotion, type AnimationPlaybackControls } from 'motion/react';
import { useEffect, useRef, type PointerEvent as RPointer } from 'react';
import { create } from 'zustand';
import { shapeOf, stepsOf, useStore } from './store';
import { all, edge, fit, isBranch, rows, type Loc } from './tree';
import type { Step } from './types';

/** What travels: existing steps or a new action. */
export interface Load { ids?: string[]; action?: string; title: string; icon: React.ReactNode; count: number }
interface Line { x: number; y: number; w: number; loc: Loc; inside: boolean }
interface DragState { load: Load | null; line: Line | null }
export const useDrag = create<DragState>(() => ({ load: null, line: null }));

const SLOP = 8; // the hand trembles; below this it is still a click
interface Ghost { x: number; y: number; w: number; vx: number; vy: number; tx: number; ty: number }
let place: (x: number, y: number) => void = () => {};
let settle: (g: Ghost, done: () => void) => void = (_, d) => d();

/** Watches one press. Short: tap. Moved: drag, glued to the point where it was grabbed. */
export function press(e: RPointer<HTMLElement>, load: () => Load | null, o: { tap?: () => void; drop: (to: Loc, l: Load) => void }) {
  if (e.button !== 0) return;
  const el = e.currentTarget, id = e.pointerId, r = el.getBoundingClientRect();
  const sx = e.clientX, sy = e.clientY, ox = Math.min(sx - r.left, 220), oy = sy - r.top;
  let on: Load | null = null, first: Step | undefined, dead = false, last = { x: sx, y: sy }, raf = 0;
  const trail: { x: number; y: number; at: number }[] = [];
  el.setPointerCapture(id);

  const aim = () => useDrag.setState({ line: locate(last.x, last.y, first) });
  const scroll = () => {
    const box = document.getElementById('steps')?.getBoundingClientRect();
    const s = document.getElementById('steps');
    if (box && s && last.x > box.left && last.x < box.right) {
      const up = box.top + 110 - last.y, down = last.y - (box.bottom - 60);
      const v = up > 0 ? -up : down > 0 ? down : 0;
      if (v) { s.scrollTop += Math.max(-18, Math.min(18, v / 4)); aim(); }
    }
    raf = requestAnimationFrame(scroll);
  };
  const moveTo = (ev: PointerEvent) => {
    if (ev.pointerId !== id || dead) return;
    last = { x: ev.clientX, y: ev.clientY };
    if (!on) {
      if (Math.hypot(last.x - sx, last.y - sy) < SLOP) return;
      on = load();
      if (!on) { dead = true; return; }
      const { action, ids } = on;
      first = action ? { id: '', action, params: {} } : all(stepsOf(useStore.getState())).find(s => ids!.includes(s.id));
      useDrag.setState({ load: on });
      raf = requestAnimationFrame(scroll);
    }
    trail.push({ ...last, at: ev.timeStamp });
    while (trail.length > 2 && ev.timeStamp - trail[0].at > 80) trail.shift();
    place(last.x - ox, last.y - oy);
    aim();
  };
  const end = (ok: boolean, ev?: PointerEvent) => {
    el.removeEventListener('pointermove', moveTo); el.removeEventListener('pointerup', up); el.removeEventListener('pointercancel', cancel);
    window.removeEventListener('keydown', key, true); cancelAnimationFrame(raf);
    if (!on) { if (ok && !dead) o.tap?.(); return; }
    const a = trail[0], b = trail.at(-1)!, dt = Math.max(1, (b?.at ?? 0) - (a?.at ?? 0)) / 1000;
    const still = !ev || ev.timeStamp - b.at > 100;
    const { line } = useDrag.getState();
    const go = ok ? line : null, l = on;
    settle({ x: last.x - ox, y: last.y - oy, w: r.width, vx: still ? 0 : (b.x - a.x) / dt, vy: still ? 0 : (b.y - a.y) / dt, tx: go ? go.x : r.left, ty: go ? go.y : r.top }, () => {});
    useDrag.setState({ line: null });
    if (go) o.drop(go.loc, l);
  };
  const up = (ev: PointerEvent) => ev.pointerId === id && end(true, ev);
  const cancel = (ev: PointerEvent) => ev.pointerId === id && end(false);
  const key = (ev: KeyboardEvent) => { if (ev.key === 'Escape' && on) { ev.preventDefault(); ev.stopPropagation(); end(false); } };
  el.addEventListener('pointermove', moveTo); el.addEventListener('pointerup', up); el.addEventListener('pointercancel', cancel);
  window.addEventListener('keydown', key, true);
}

/** The gap nearest to the pointer. Rows tell their place in data attributes. Only a branch fits between an If and its Else. */
export function locate(x: number, y: number, first?: Step): Line | null {
  const box = document.getElementById('steps')?.getBoundingClientRect();
  if (!box || x < box.left - 20 || x > box.right + 20 || y < box.top || y > box.bottom) return null;
  const list = [...document.querySelectorAll<HTMLElement>('#steps [data-row]')];
  if (!list.length) return { x: box.left + 24, y: box.top + 120, w: box.width - 48, loc: { parent: null, index: 0 }, inside: false };
  let lo = 0, hi = list.length - 1;
  while (lo < hi) { const m = (lo + hi) >> 1; if (list[m].getBoundingClientRect().bottom < y) lo = m + 1; else hi = m; }
  const el = list[lo], r = el.getBoundingClientRect(), d = el.dataset;
  const parent = d.parent || null, index = +d.index!, inner = +d.pad!, left = r.left + inner;
  const s = useStore.getState(), steps = stepsOf(s), branch = isBranch(shapeOf(first?.action ?? ''));
  const line = (yy: number, loc: Loc, extra = 0, inside = false): Line => {
    const to = fit(steps, loc, first, shapeOf);
    if (to.parent === loc.parent && to.index === loc.index) return { x: left + extra, y: yy, w: r.right - left - extra - 12, loc, inside };
    // The step will not land here, so the line goes to where it will.
    const e = edge(rows(steps, shapeOf, s.closed), to), at = list[e.row], b = at.getBoundingClientRect(), from = b.left + +at.dataset.pad! + e.shift;
    return { x: from, y: b.top + b.height * e.part, w: b.right - from - 12, loc: to, inside: e.part === 0.5 };
  };
  const upper = y < r.top + r.height / 2;
  if (d.row === 'empty') return line(r.top + r.height / 2, { parent, index: 0 }, 0, true);
  const before = upper && d.branch && !branch ? list[lo - 1] : undefined;
  if (before?.dataset.row === 'end') return line(r.top, { parent: before.dataset.step!, index: +before.dataset.kids! }, 24);
  if (d.row === 'end') return upper || (!d.last && !branch) ? line(r.top, { parent: d.step!, index: +d.kids! }, 24) : line(r.bottom, { parent, index: index + 1 });
  if (upper) return line(r.top, { parent, index });
  return d.open ? line(r.bottom, { parent: d.step!, index: 0 }, 24) : line(r.bottom, { parent, index: index + 1 });
}

export function DragLayer() {
  const { load, line } = useDrag();
  const calm = useReducedMotion();
  const x = useMotionValue(0), y = useMotionValue(0), alpha = useMotionValue(1);
  const lx = useMotionValue(0), ly = useMotionValue(0), lw = useMotionValue(0);
  const running = useRef<AnimationPlaybackControls[]>([]), shown = useRef(false);

  useEffect(() => {
    place = (px, py) => { running.current.forEach(a => a.stop()); running.current = []; alpha.jump(1); x.jump(px); y.jump(py); };
    settle = g => {
      const done = () => useDrag.setState({ load: null });
      if (calm) return done();
      // The ghost carries on at the speed of the hand and fades while it lands.
      const fast = Math.hypot(g.vx, g.vy) > 300;
      const spring = { type: 'spring', bounce: fast ? 0.15 : 0, duration: 0.35 } as const;
      running.current = [animate(x, g.tx, { ...spring, velocity: g.vx }), animate(y, g.ty, { ...spring, velocity: g.vy }), animate(alpha, 0, { duration: 0.22, ease: 'easeIn', onComplete: done })];
    };
  }, [calm]);
  useEffect(() => {
    if (!line) { shown.current = false; return; }
    const spring = { type: 'spring', bounce: 0, duration: 0.2 } as const;
    if (!shown.current || calm) { lx.jump(line.x); ly.jump(line.y); lw.jump(line.w); } else { animate(lx, line.x, spring); animate(ly, line.y, spring); animate(lw, line.w, spring); }
    shown.current = true;
  }, [line?.x, line?.y, line?.w]);

  return (
    <div className="drag-layer" aria-hidden>
      <AnimatePresence>{line && <motion.div key="line" className={'drop-line' + (line.inside ? ' inside' : '')} style={{ x: lx, y: ly, width: lw }} initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }} transition={{ duration: 0.12 }} />}</AnimatePresence>
      {load && <motion.div className="ghost" style={{ x, y, opacity: alpha }}>{load.icon}<span>{load.title}</span>{load.count > 1 && <b>{load.count}</b>}</motion.div>}
    </div>
  );
}
