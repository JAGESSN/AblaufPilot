import { X } from 'lucide-react';
import { AnimatePresence, motion, useReducedMotion } from 'motion/react';
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { create } from 'zustand';
import { closeAssistant } from './Assistant';
import { closeHelp, helpOpen, printing } from './Help';
import { t, useStore } from './store';
import { TOURS, type Now, type Tour } from './tours';
import { all } from './tree';
import { closePop, IconButton, menuAt } from './ui';

const useTour = create<{ tour: Tour | null; at: number }>(() => ({ tour: null, at: 0 }));
const get = useTour.getState, set = useTour.setState;
const named = (name: string) => document.querySelectorAll<HTMLElement>('[data-tour="' + name + '"]');
/** What was on the page when the current stop and the one before it began. */
let present = new Set<Element>(), earlier = present;
/** Of several, the one the user has just made. */
const shown = (name: string) => { const l = [...named(name)].filter(e => e.getClientRects().length > 0 && !e.closest('[inert]')); return l.find(e => !earlier.has(e)) ?? l[0]; };

function look(): Now {
  const s = useStore.getState(), steps = s.doc?.flow.subflows.flatMap(x => all(x.steps)) ?? [], see = (n: string) => named(n).length;
  return {
    view: s.view, flow: s.doc?.flow.name ?? null, flows: s.flows.length, steps: steps.length, actions: steps.map(x => x.action), elements: s.doc?.elements.length ?? 0, breaks: s.breaks.size, text: steps.find(x => x.action === 'dialog.message')?.params.text ?? '',
    side: s.side, drawer: s.drawer, run: s.run && s.run.flow === s.doc?.flow.name ? s.run.state : null, current: s.run?.current, result: s.result, provider: s.settings.ai.provider, model: s.settings.ai.model, agents: s.settings.agents.enabled,
    help: helpOpen(), printing: printing(), see, triggers: see('trigger'), secrets: see('secret'),
  };
}
let first: Now, then: Now, begun = 0;
/** Goes to this stop, or to the first one after it that is still to do. */
function enter(tour: Tour, at: number) {
  const now = look();
  while (at < tour.stops.length && ((tour.stops[at].when && !tour.stops[at].when!(now)) || tour.stops[at].done?.(now, now, first))) at++;
  then = now;
  earlier = present;
  present = new Set(document.querySelectorAll('[data-tour]'));
  set(at < tour.stops.length ? { tour, at } : { tour: null });
}
export function startTour(id: string) {
  const tour = TOURS.find(x => x.id === id);
  if (!tour) return;
  closePop(); closeHelp(); closeAssistant();
  // The windows that just closed must not count as steps already done.
  requestAnimationFrame(() => { first = look(); begun = performance.now(); present = new Set(document.querySelectorAll('[data-tour]')); enter(tour, 0); });
}
export const endTour = () => set({ tour: null });
export const tourMenu = (at: HTMLElement) => menuAt(at, TOURS.map(x => ({ label: t(x.de, x.en), run: () => startTour(x.id) })));
/** Esc ends the tour, but first closes what lies on top. */
export function tourKey() {
  if (!get().tour || document.querySelector('.pop') || useStore.getState().palette) return false;
  endTour();
  return true;
}

interface Box { x: number; y: number; w: number; h: number }
const box = (e: Element): Box => { const r = e.getBoundingClientRect(); return { x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height) }; };
const hit = (a: Box, b: Box) => a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;
const GAP = 16, EDGE = 12;
/** Next to the control and its menu, never on top of them. */
function beside(goal: Box | null, menu: Box | null, w: number, h: number, column: boolean) {
  const W = innerWidth, H = innerHeight, corner = { x: W - w - 24, y: H - h - 56 };
  const o = menu ?? goal;
  if (!o) return corner;
  const cx = Math.max(EDGE, Math.min(W - w - EDGE, o.x + o.w / 2 - w / 2)), cy = Math.max(EDGE, Math.min(H - h - EDGE, o.y + o.h / 2 - h / 2));
  const ways = [{ x: cx, y: o.y + o.h + GAP }, { x: o.x + o.w + GAP, y: cy }, { x: o.x - w - GAP, y: cy }, { x: cx, y: o.y - h - GAP }];
  // In a side column the space below is needed, so the card stands next to it.
  if (column) ways.push(ways.shift()!);
  return ways.find(p => p.x >= EDGE && p.y >= EDGE && p.x + w <= W - EDGE && p.y + h <= H - EDGE) ?? corner;
}

export function TourLayer() {
  const tour = useTour(s => s.tour);
  return createPortal(<AnimatePresence>{tour && <Guide key={tour.id} tour={tour} />}</AnimatePresence>, document.body);
}
function Guide({ tour }: { tour: Tour }) {
  const at = useTour(s => (s.tour === tour ? s.at : tour.stops.length - 1)), stop = tour.stops[at], calm = useReducedMotion();
  const [{ goal, menu, lost, column }, setSpot] = useState<{ goal: Box | null; menu: Box | null; lost: boolean; column: boolean }>({ goal: null, menu: null, lost: false, column: false });
  const card = useRef<HTMLDivElement>(null), next = useRef<HTMLButtonElement>(null), [size, setSize] = useState({ w: 300, h: 150 }), moved = useRef(at);

  useEffect(() => {
    const start = performance.now(), before = tour.stops[at - 1];
    let id = 0, gone = 0, found = false, placed = false, same = '', since = 0, last = '';
    const tick = () => {
      id = requestAnimationFrame(tick);
      if (get().tour !== tour) return;
      const now = look(), clock = performance.now();
      if (stop.done?.(now, then, first)) {
        const key = now.text + '|' + now.model;
        if (key !== same) { same = key; since = clock; }
        if (!stop.settle || clock - since > 1300) return enter(tour, at + 1);
      }
      const el = shown(stop.at);
      if (el) {
        gone = 0;
        if (!found) {
          found = true;
          const r = el.getBoundingClientRect();
          if (r.top < 0 || r.bottom > innerHeight) el.scrollIntoView({ block: 'center', behavior: calm ? 'auto' : 'smooth' });
        }
        // The keyboard follows, unless someone is busy elsewhere. What was just closed gives it back only after a moment.
        const a = document.activeElement, opening = start - begun < 100;
        if (!placed && clock - start < 1000 && (opening ? clock - start > 250 : !a || a === document.body || a.id === 'steps' || a.closest('.tour') || (a.closest('.help') && !helpOpen()) || (before && !before.settle && a.closest('[data-tour="' + before.at + '"]')))) {
          placed = true;
          (stop.done ? (el.matches('button, input, textarea, select') ? el : el.querySelector<HTMLElement>('button, input, textarea, select')) : next.current)?.focus({ preventScroll: true });
        }
      } else {
        gone ||= clock;
        // A closing menu fades for a moment, and a page needs one to appear.
        const back = clock - gone > 700 && stop.back ? tour.stops.findIndex(x => x.at === stop.back) : -1;
        if (back >= 0 && back < at) return enter(tour, back);
        if (clock - gone < 700) return;
      }
      // A form that opened over the control hides it: then the card belongs to the form.
      const pop = document.querySelector('.pop'), over = pop && el && !pop.contains(el) && hit(box(pop), box(el)), spot = { goal: el && !over ? box(el) : null, menu: pop ? box(pop) : null, lost: !el, column: !!el?.closest('.side') }, text = JSON.stringify(spot);
      if (text !== last) { last = text; setSpot(spot); }
    };
    tick();
    return () => cancelAnimationFrame(id);
  }, [tour, at]);
  useLayoutEffect(() => { const c = card.current; if (c && (c.offsetWidth !== size.w || c.offsetHeight !== size.h)) setSize({ w: c.offsetWidth, h: c.offsetHeight }); });

  // From control to control it travels, with a scrolling or resizing page it simply stays attached.
  const jump = moved.current === at || calm;
  useEffect(() => { if (goal) { const id = setTimeout(() => { moved.current = at; }, 450); return () => clearTimeout(id); } }, [at, !goal]);
  const way = jump ? { duration: 0 } : { type: 'spring', bounce: 0, duration: 0.4 } as const, soft = { type: 'spring', bounce: 0, duration: 0.3 } as const;
  const p = beside(goal, menu, size.w, size.h, column), [title, text] = stop[t('de', 'en') as 'de'], end = at === tour.stops.length - 1, pad = 5;
  return <motion.div className="tour" initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }} transition={{ duration: 0.15 }}>
    {goal && <motion.div className="tour-ring" aria-hidden initial={false} animate={{ x: goal.x - pad, y: goal.y - pad, width: goal.w + 2 * pad, height: goal.h + 2 * pad }} transition={way} />}
    <motion.div ref={card} className="tour-card" role="region" aria-label={t('Führung: ', 'Tour: ') + t(tour.de, tour.en)} initial={false} animate={{ x: p.x, y: p.y }} transition={way}>
      <header><small>{t(tour.de, tour.en)}</small><IconButton icon={X} label={t('Führung beenden', 'End tour')} keys="Esc" onClick={endTour} /></header>
      <motion.div key={at + (lost ? 'x' : '')} role="status" initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={soft}><h3>{title}</h3>
        <p>{lost ? (stop.lost ? t(...stop.lost) : t('Die Stelle ist gerade nicht zu sehen. Es geht weiter, sobald sie wieder da ist.', 'This place is not visible right now. The tour continues once it is back.')) : text}</p></motion.div>
      <footer><progress max={tour.stops.length} value={at + 1} aria-label={t('Fortschritt', 'Progress')} />
        {end ? <button ref={next} type="button" className="primary" onClick={endTour}>{t('Fertig', 'Done')}</button> : (stop.next || !stop.done) && <button ref={next} type="button" className={stop.done ? 'second' : 'primary'} onClick={() => enter(tour, at + 1)}>{t('Weiter', 'Next')}</button>}</footer>
    </motion.div>
  </motion.div>;
}
