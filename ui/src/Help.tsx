import { ArrowLeft, Compass, Info, Lightbulb, Printer, Search, TriangleAlert, X } from 'lucide-react';
import { AnimatePresence, motion, useReducedMotion } from 'motion/react';
import { Fragment, memo, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { create } from 'zustand';
import { blocks, inline, plainText } from './markdown';
import { search } from './search';
import { ask, t, toast, useStore } from './store';
import { startTour, tourMenu } from './Tour';
import { tourAt } from './tours';
import type { Hit } from './types';
import { IconButton, menuAt } from './ui';

interface Section { slug: string; level: number; title: string; text: string; action?: string }
interface Chapter { id: string; title: string; part: string; sections: Section[] }
interface Place { chapter: string; slug: string }
type Extent = 'chapter' | 'manual' | 'all';
const REFERENCE = 'aktionen';
const PICTURES = import.meta.glob<string>('../../docs/bilder/*.png', { eager: true, query: '?url', import: 'default' });
const picture = (src: string) => Object.entries(PICTURES).find(([p]) => p.split('/').pop() === src.split('/').pop())?.[1];

const useHelp = create<{ open: boolean; quick: boolean; lang: string; chapters: Chapter[]; trail: Place[]; paper: Chapter[] | null }>(() => ({ open: false, quick: false, lang: '', chapters: [], trail: [], paper: null }));
const get = useHelp.getState, set = useHelp.setState;
export const useHelpOpen = () => useHelp(s => s.open);
export const helpOpen = () => get().open;
export const printing = () => !!get().paper;

async function load() {
  const lang = useStore.getState().settings.language;
  if (get().lang === lang) return true;
  const chapters = await ask<Chapter[]>('manual');
  if (chapters) set({ chapters, lang, trail: [] });
  return !!chapters;
}
/** at: "chapter#slug", or the id of an action. Opened by a key it is simply there; opened by a click it arrives. */
export async function openHelp(at = '', quick = false) {
  if (!(await load())) return;
  const { chapters } = get(), [c, slug = ''] = at.split('#');
  const a = chapters.at(-1)!.sections.find(s => s.action === at);
  const to = a ? { chapter: REFERENCE, slug: a.slug } : chapters.some(x => x.id === c) ? { chapter: c, slug } : null;
  set(s => ({ open: true, quick, trail: to ? [...s.trail, to] : s.trail.length ? s.trail : [{ chapter: chapters[0].id, slug: '' }] }));
}
export const closeHelp = (quick = false) => set({ open: false, quick });
const go = (chapter: string, slug = '') => set(s => ({ trail: [...s.trail.slice(-49), { chapter, slug }] }));
const back = () => set(s => (s.trail.length > 1 ? { trail: s.trail.slice(0, -1) } : s));

/** F1 without a selected action opens the last place again. */
export function helpKey() {
  if (get().open) return closeHelp(true);
  const s = useStore.getState(), id = s.view === 'designer' && s.sel.length === 1 && find(s.sel[0]);
  void openHelp(id || '', true);
}
function find(id: string) {
  const walk = (l: { id: string; action: string; children?: any[] }[]): string | undefined => { for (const x of l) { const r = x.id === id ? x.action : walk(x.children ?? []); if (r) return r; } };
  return walk(useStore.getState().doc?.flow.subflows.flatMap(x => x.steps) ?? []);
}

// ---- printing
export async function printHelp(what: Extent) {
  if (!(await load())) return;
  const { chapters, trail } = get();
  set({ paper: what === 'all' ? chapters : what === 'manual' ? chapters.filter(c => c.id !== REFERENCE) : [chapters.find(c => c.id === trail.at(-1)?.chapter) ?? chapters[0]] });
}
export function printMenu(at?: HTMLElement | null) {
  const from = at ?? document.getElementById('print');
  if (from) menuAt(from, [
    { label: t('Dieses Kapitel', 'This chapter'), run: () => void printHelp('chapter') },
    { label: t('Ganzes Handbuch', 'Whole manual'), run: () => void printHelp('manual') },
    { label: t('Handbuch mit allen Aktionen', 'Manual with all actions'), run: () => void printHelp('all') },
  ], 'print-menu');
}
/** The pages exist only while printing, next to the app instead of inside it, so no scroll area cuts them. */
export function Paper() {
  const paper = useHelp(s => s.paper), version = useStore(s => s.version), ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!paper) return;
    let gone = false;
    const title = document.title, done = () => { document.title = title; set({ paper: null }); };
    window.addEventListener('afterprint', done, { once: true });
    void Promise.allSettled([...ref.current!.querySelectorAll('img')].map(i => i.decode())).then(() => {
      if (gone) return;
      document.title = 'AblaufPilot ' + (paper.length > 1 ? t('Handbuch', 'Manual') : paper[0].title);
      try { window.print(); } catch { done(); toast(t('Der Druckdialog lässt sich nicht öffnen.', 'The print dialog cannot be opened.'), true); }
    });
    return () => { gone = true; window.removeEventListener('afterprint', done); };
  }, [paper]);
  if (!paper) return null;
  return createPortal(<div className="paper" ref={ref}>
    {paper.length > 1 && <section className="cover"><h1>AblaufPilot</h1><p>{t('Handbuch', 'Manual')} · Version {version}</p>
      <h2>{t('Inhalt', 'Contents')}</h2><ol>{paper.map(c => <li key={c.id}><a href={'#' + c.id}>{c.title}</a><ul>{c.sections.filter(s => s.level === 2).map(s => <li key={s.slug}><a href={'#' + c.id + '/' + s.slug}>{s.title}</a></li>)}</ul></li>)}</ol></section>}
    {paper.map(c => <article className="prose" key={c.id}><Body ids chapter={c} link={(to, x, k) => { const p = place(c.id, to); return p && paper.some(o => o.id === p.chapter) ? <a key={k} href={'#' + p.chapter + (p.slug && '/' + p.slug)}>{x}</a> : <Fragment key={k}>{x}</Fragment>; }} /></article>)}
  </div>, document.body);
}

// ---- reading
const place = (from: string, to: string): Place | null => { if (/^[a-z]+:/i.test(to)) return null; const [f, slug = ''] = to.split('#'); return { chapter: f ? f.replace(/\.md$/, '') : from, slug }; };
const NOTES: Record<'tip' | 'note' | 'warning', { icon: typeof Info; name: [string, string] }> = { tip: { icon: Lightbulb, name: ['Tipp', 'Tip'] }, note: { icon: Info, name: ['Hinweis', 'Note'] }, warning: { icon: TriangleAlert, name: ['Achtung', 'Careful'] } };
type Link = (to: string, text: ReactNode, key: number) => ReactNode;
export function Blocks({ text, link }: { text: string; link: Link }) {
  const x = (s: string) => inline(s, link);
  return <>{blocks(text).map((b, n) => {
    switch (b.k) {
      case 'code': return <pre key={n}>{b.text}</pre>;
      case 'img': return <figure key={n}><img src={picture(b.src)} alt={b.alt} /><figcaption aria-hidden>{b.alt}</figcaption></figure>;
      case 'note': { const Icon = NOTES[b.kind].icon; return <div key={n} role="note" className={'notice ' + b.kind}><Icon /><p><b>{t(...NOTES[b.kind].name)}</b>{x(b.text)}</p></div>; }
      case 'table': return <table key={n}><thead><tr>{b.head.map((h, j) => <th key={j}>{x(h)}</th>)}</tr></thead><tbody>{b.rows.map((r, j) => <tr key={j}>{r.map((d, m) => <td key={m}>{x(d)}</td>)}</tr>)}</tbody></table>;
      case 'ul': return <ul key={n}>{b.items.map((d, j) => <li key={j}>{x(d)}</li>)}</ul>;
      case 'ol': return <ol key={n}>{b.items.map((d, j) => <li key={j}>{x(d)}</li>)}</ol>;
      default: return <p key={n}>{x(b.text)}</p>;
    }
  })}</>;
}
/** Only the printed pages carry ids: a second set on screen would catch their links and page numbers. */
const Body = memo(function Body({ chapter: c, link, ids }: { chapter: Chapter; link: Link; ids?: boolean }) {
  return <>{c.sections.map((s, i) => {
    const H = ('h' + s.level) as 'h2', tour = !ids && tourAt(c.id, s.slug);
    return <section key={s.slug} id={ids ? (i ? c.id + '/' + s.slug : c.id) : undefined} data-slug={s.slug} data-level={s.level}><H>{s.title}</H>
      {tour && <button type="button" className="second show" onClick={() => startTour(tour.id)}><Compass />{t('Zeig es mir', 'Show me')}</button>}
      <Blocks text={s.text} link={link} /></section>;
  })}</>;
});

export function Help() {
  const { open, quick } = useHelp(), calm = useReducedMotion();
  const away = quick ? {} : calm ? { opacity: 0 } : { opacity: 0, scale: 0.97, y: 14, filter: 'blur(6px)' };
  return <AnimatePresence custom={quick}>{open && <motion.div key="help" className="scrim help-scrim" initial={quick ? false : { opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }} transition={{ duration: quick ? 0 : 0.18 }} onPointerDown={e => e.target === e.currentTarget && closeHelp()}>
    <motion.div className="help" role="dialog" aria-modal aria-label={t('Hilfe', 'Help')} initial={quick ? false : away} animate={{ opacity: 1, scale: 1, y: 0, filter: 'blur(0px)' }} exit={away} transition={{ type: 'spring', bounce: 0, duration: quick ? 0.01 : 0.35 }}><Reader /></motion.div>
  </motion.div>}</AnimatePresence>;
}
function Reader() {
  const { chapters, trail } = useHelp(), at = trail.at(-1)!, chapter = chapters.find(c => c.id === at.chapter) ?? chapters[0];
  const [q, setQ] = useState(''), [mark, setMark] = useState(0), [far, setFar] = useState<Hit[]>([]), [here, setHere] = useState('');
  const page = useRef<HTMLDivElement>(null), list = useRef<HTMLDivElement>(null), before = useRef(document.activeElement as HTMLElement);
  useEffect(() => { const b = before.current; return () => { if (b?.isConnected) requestAnimationFrame(() => b.focus()); }; }, []);

  const every = useMemo(() => chapters.flatMap(c => c.sections.map(s => ({ chapter: c.id, slug: s.slug, title: s.title, in: c.title, body: plainText(s.text) }))), [chapters]);
  const near = useMemo<Hit[]>(() => (q.trim() ? search(q, every, h => h.title, h => h.body).slice(0, 40) : []), [q, every]);
  // The strict search wants every word. A whole question goes to the forgiving one.
  useEffect(() => {
    setFar([]);
    if (!q.trim() || near.length) return;
    let old = false;
    void ask<Hit[]>('manual.find', { text: q }).then(r => { if (!old && r) setFar(r); });
    return () => { old = true; };
  }, [q, near]);
  const hits = near.length ? near : far;

  useEffect(() => {
    const goal = at.slug && page.current?.querySelector<HTMLElement>(`[data-slug="${CSS.escape(at.slug)}"]`);
    setHere(at.slug);
    if (!goal) { page.current!.scrollTop = 0; return; }
    // Sections have a guessed height until they are drawn, so the first jump only comes close.
    let left = 8, id = 0;
    const jump = () => { goal.scrollIntoView({ block: 'start' }); if (left--) id = requestAnimationFrame(jump); };
    jump();
    return () => cancelAnimationFrame(id);
  }, [at, chapter]);
  useEffect(() => { list.current?.querySelector('[aria-selected=true], [aria-current=location]')?.scrollIntoView({ block: 'nearest' }); }, [mark, here]);
  const spy = () => {
    const top = page.current!.getBoundingClientRect().top + 90; let s = '';
    for (const x of page.current!.querySelectorAll<HTMLElement>('[data-level="2"]')) { if (x.getBoundingClientRect().top > top) break; s = x.dataset.slug!; }
    setHere(s);
  };
  const link: Link = useMemo(() => (to, x, k) => { const p = place(chapter.id, to); return p ? <button key={k} type="button" className="link" onClick={() => go(p.chapter, p.slug)}>{x}</button> : <Fragment key={k}>{x}</Fragment>; }, [chapter.id]);
  const parent = useMemo(() => { let two = ''; const m = new Map<string, string>(); for (const s of chapter.sections) { if (s.level === 2) two = s.slug; m.set(s.slug, two); } return m; }, [chapter]);

  return <>
    <aside>
      <div className="search"><Search /><input id="help-search" autoFocus value={q} spellCheck={false} placeholder={t('Handbuch durchsuchen', 'Search the manual')} aria-label={t('Handbuch durchsuchen', 'Search the manual')} onChange={e => { setQ(e.target.value); setMark(0); }}
        onKeyDown={e => { if (e.key === 'ArrowDown') { e.preventDefault(); setMark(Math.min(hits.length - 1, mark + 1)); } else if (e.key === 'ArrowUp') { e.preventDefault(); setMark(Math.max(0, mark - 1)); } else if (e.key === 'Enter' && hits[mark]) go(hits[mark].chapter, hits[mark].slug); else if (e.key === 'Escape' && q) { e.stopPropagation(); setQ(''); } }} />
        {q && <button type="button" className="clear" aria-label={t('Suche leeren', 'Clear search')} onClick={() => setQ('')}><X /></button>}</div>
      <div className="scroll toc" ref={list}>{q.trim()
        ? <div role="listbox" aria-label={t('Treffer', 'Results')}>{hits.map((h, i) => <button key={h.chapter + h.slug} type="button" tabIndex={-1} role="option" aria-selected={i === mark} className="hit" onClick={() => { setMark(i); go(h.chapter, h.slug); }}><span>{h.title}</span>{h.title !== h.in && <small>{h.in}</small>}</button>)}
            {!hits.length && <p className="none">{t('Dazu steht nichts im Handbuch.', 'The manual has nothing on that.')}</p>}</div>
        : <nav aria-label={t('Inhalt', 'Contents')}>{chapters.map((c, i) => <Fragment key={c.id}>{c.part !== chapters[i - 1]?.part && <h4>{c.part}</h4>}<button type="button" aria-current={c === chapter ? 'page' : undefined} onClick={() => go(c.id)}>{c.title}</button>
            {c === chapter && c.sections.filter(s => s.level === 2).map(s => <button key={s.slug} type="button" className="sub" aria-current={s.slug === (parent.get(here) ?? '') ? 'location' : undefined} onClick={() => go(c.id, s.slug)}>{s.title}</button>)}</Fragment>)}</nav>}</div>
    </aside>
    <div className="page-box">
      <div className="help-bar"><IconButton icon={ArrowLeft} label={t('Zurück', 'Back')} keys={t('Alt+Pfeil links', 'Alt+Left')} disabled={trail.length < 2} onClick={back} /><span className="grow" />
        <button type="button" className="text" aria-haspopup="menu" onClick={e => tourMenu(e.currentTarget)}><Compass />{t('Führungen', 'Tours')}</button>
        <button id="print" data-tour="print" type="button" className="text" title={t('Strg+P', 'Ctrl+P')} onClick={e => printMenu(e.currentTarget)}><Printer />{t('Drucken', 'Print')}</button><IconButton icon={X} label={t('Hilfe schließen', 'Close help')} keys="F1" onClick={() => closeHelp()} /></div>
      <div className="read" ref={page} tabIndex={0} onScroll={spy}><article className="prose"><Body chapter={chapter} link={link} /></article></div>
    </div>
  </>;
}
/** Keys while the help is open. The page below must not react. */
export function helpKeys(e: KeyboardEvent) {
  const k = e.key.toLowerCase(), mod = e.ctrlKey && !e.altKey, run = (f: () => void) => { e.preventDefault(); f(); };
  if (e.key === 'F1' || (e.key === 'Escape' && !document.querySelector('.pop'))) return run(() => closeHelp(true));
  if (mod && k === 'p') return run(() => printMenu());
  if (mod && k === 'f') return run(() => { const i = document.querySelector<HTMLInputElement>('#help-search'); i?.focus(); i?.select(); });
  if (e.altKey && e.key === 'ArrowLeft') return run(back);
  if (e.key === 'F5' || (mod && 'rnk'.includes(k))) e.preventDefault();
}
