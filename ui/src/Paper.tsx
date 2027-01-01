import { Fragment, useEffect, useMemo, useRef, useState } from 'react';
import { createPortal, flushSync } from 'react-dom';
import { Body, paperTitle, place, REFERENCE, useHelp, type Chapter } from './Help';
import { ask, t, toast, useStore } from './store';
import COVER_DE from '../../docs/bilder/designer.png';
import COVER_EN from '../../docs/bilder/designer-en.png';

type Places = { title: string; page: number }[];
const same = (a: Places, b: Places) => a.length === b.length && a.every((x, i) => x.page === b[i].page);

/** The pages exist only while printing, next to the app instead of inside it, so no scroll area cuts them. */
export function Paper() {
  const job = useHelp(s => s.paper), ref = useRef<HTMLDivElement>(null), [places, setPlaces] = useState<Places>([]);
  useEffect(() => {
    if (!job) return;
    let gone = false;
    const title = document.title, done = () => { document.title = title; useHelp.setState({ paper: null }); };
    setPlaces([]);
    document.title = paperTitle(job.chapters);
    const save = async (file: string) => {
      // The first print shows where every heading stands, the second one has the numbers. Only if these moved something it takes another.
      let now = await ask<Places>('manual.pdf');
      for (let i = 0; now && i < 3; i++) {
        const before = now;
        flushSync(() => setPlaces(before));
        now = await ask<Places>('manual.pdf', { path: file });
        if (now && (same(before, now) || i === 2)) { toast(t('Das PDF ist gespeichert.', 'The PDF is saved.'), false, { label: t('Öffnen', 'Open'), run: () => void ask('manual.open') }); break; }
      }
      done();
    };
    void Promise.allSettled([...ref.current!.querySelectorAll('img')].map(i => i.decode())).then(() => {
      if (gone) return;
      if (job.file) return void save(job.file);
      window.addEventListener('afterprint', done, { once: true });
      try { window.print(); } catch { done(); toast(t('Der Druckdialog lässt sich nicht öffnen.', 'The print dialog cannot be opened.'), true); }
    });
    return () => { gone = true; window.removeEventListener('afterprint', done); };
  }, [job]);
  return job && createPortal(<div className="paper" ref={ref}><Pages chapters={job.chapters} places={places} /></div>, document.body);
}

const css = (s: string) => '"' + s.replace(/["\\]/g, '\\$&') + '"';
function Pages({ chapters, places }: { chapters: Chapter[]; places: Places }) {
  const all = useHelp(s => s.chapters), version = useStore(s => s.version), book = chapters.length > 1, name = 'AblaufPilot ' + t('Handbuch', 'Manual');
  const number = useMemo(() => new Map(all.filter(c => !c.id.startsWith('00-')).map((c, i) => [c.id, i + 1])), [all]);
  // The bookmarks of the PDF are the headings in their order: first the contents, then every section.
  const page = useMemo(() => { const m = new Map<string, number>(); let i = 1; for (const c of chapters) for (const s of c.sections) m.set(c.id + '/' + s.slug, places[i++]?.page); return m; }, [chapters, places]);
  const row = (c: Chapter, slug: string, title: string, top: boolean) => <a key={slug} className={top ? 'chapter' : ''} href={'#' + c.id + (top ? '' : '/' + slug)}>{top && <b>{number.get(c.id)}</b>}<span>{title}</span><i /><em>{page.get(c.id + '/' + slug)}</em></a>;
  const link = (c: Chapter) => (to: string, x: React.ReactNode, k: number) => { const p = place(c.id, to); return p && chapters.some(o => o.id === p.chapter) ? <a key={k} href={'#' + p.chapter + (p.slug && '/' + p.slug)}>{x}</a> : <span key={k} className="away">{x}</span>; };
  return <>
    {/* One kind of page for each chapter, because its name stands at the top of every page. */}
    <style>{`@media print { @page toc { @bottom-left { content: ${css(name)}; } } ${chapters.map((c, i) => `@page k${i} { @bottom-left { content: ${css(name)}; } @top-left { content: ${css(c.title)}; } @top-right { content: ${css(c.part)}; } }`).join(' ')} }`}</style>
    {book && <><section className="cover">
      <div className="cover-name"><Logo /><div><p className="cover-app">AblaufPilot</p><p className="cover-kind">{t('Handbuch', 'Manual')}</p></div></div>
      <p className="cover-line"><b>{t('Windows-Abläufe automatisieren.', 'Automate work on Windows.')}</b> {t('Lokal. Ohne Konto. In einer einzigen Datei.', 'Local. No account. In a single file.')}</p>
      <img src={t(COVER_DE, COVER_EN)} alt="" /><p className="cover-version">Version {version}</p>
    </section>
    <section className="imprint"><div>
      <p><b>AblaufPilot, {t('Handbuch', 'Manual')}</b><br />Version {version}<br />{t('Erstellt am', 'Made on')} {new Date().toLocaleDateString(t('de-DE', 'en-GB'), { day: 'numeric', month: 'long', year: 'numeric' })}</p>
      <p>{t('Dieses Handbuch steckt auch im Programm: F1 öffnet es, mit Suche und mit Führungen, die dir jeden Schritt zeigen.', 'This manual is also part of the program: F1 opens it, with a search and with tours that show you each step.')}</p>
      <p>Copyright © JAGESSN. {t('AblaufPilot steht unter der MIT-Lizenz und wird ohne Gewähr bereitgestellt.', 'AblaufPilot is under the MIT licence and is provided without warranty.')}</p>
      <p>{t('AblaufPilot ist ein unabhängiges Projekt und steht in keiner Verbindung zu den Inhabern der genannten Marken; es wird von ihnen weder unterstützt noch geprüft. Microsoft, Windows, Excel, Edge und PowerShell sind Marken der Microsoft-Unternehmensgruppe, Chrome und Gemini sind Marken von Google LLC, Claude ist eine Marke von Anthropic, OpenAI eine Marke von OpenAI, NVIDIA eine Marke der NVIDIA Corporation, SAP und SAP Fiori sind Marken der SAP SE. Alle weiteren Namen gehören ihren jeweiligen Inhabern.', 'AblaufPilot is an independent project and has no connection to the owners of the trademarks named here; they neither support nor review it. Microsoft, Windows, Excel, Edge and PowerShell are trademarks of the Microsoft group of companies, Chrome and Gemini are trademarks of Google LLC, Claude is a trademark of Anthropic, OpenAI a trademark of OpenAI, NVIDIA a trademark of NVIDIA Corporation, SAP and SAP Fiori are trademarks of SAP SE. All other names belong to their respective owners.')}</p>
    </div></section>
    <nav className="contents" style={{ page: 'toc' }}><h1>{t('Inhalt', 'Contents')}</h1>{chapters.map((c, i) => <Fragment key={c.id}>{c.part !== chapters[i - 1]?.part && <p className="contents-part">{c.part}</p>}
      <div className="contents-chapter">{row(c, c.sections[0].slug, c.title, true)}<div>{c.sections.filter(s => s.level === 2).map(s => row(c, s.slug, s.title, false))}</div></div></Fragment>)}</nav></>}
    {chapters.map((c, i) => <article className={'prose' + (c.id === REFERENCE ? ' reference' : c.id.startsWith('00-') ? ' guide' : '')} key={c.id} style={{ page: 'k' + i }}>
      <p className="eyebrow">{number.has(c.id) ? t('Kapitel ', 'Chapter ') + number.get(c.id) : name}</p><Body ids chapter={c} link={link(c)} /></article>)}
  </>;
}
const Logo = () => <svg viewBox="0 0 64 64" aria-hidden><defs><linearGradient id="logo" x1="0" y1="0" x2="0" y2="1"><stop stopColor="#4a90ff" /><stop offset="1" stopColor="#1c54d6" /></linearGradient></defs><rect x="2" y="2" width="60" height="60" rx="14" fill="url(#logo)" /><path d="M19 20C44 20 20 44 45 44" fill="none" stroke="#fff" strokeWidth="5" strokeLinecap="round" /><circle cx="19" cy="20" r="7" fill="#fff" /><circle cx="45" cy="44" r="7" fill="#fff" /></svg>;
