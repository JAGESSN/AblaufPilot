import { ChevronRight, CirclePlay, ClipboardCopy, ClipboardPaste, CopyPlus, Eye, EyeOff, Plus, Scissors, Trash2, TriangleAlert, CircleDot } from 'lucide-react';
import { memo, useMemo, type KeyboardEvent, type ReactNode } from 'react';
import { press } from './drag';
import { addAction, deleteSteps, duplicateSteps, edit, moveSteps, nudge, paste, reveal, secs, shapeOf, start, stepsOf, t, toast, toggleBreak, toggleSteps, tx, useStore, veil } from './store';
import { all, find, holds, insert, isActive, isBranch, newId, rows, span, type Row } from './tree';
import type { ActionDef, Step } from './types';
import { ActionIcon, menuAt } from './ui';

const set = useStore.setState;

/** %Variables% stand out, %% is a percent sign, everything else is plain text. */
export const rich = (s: string): ReactNode[] => s.split(/(%%|%[^%\n]+%)/).map((p, i) => (p === '%%' ? '%' : i % 2 ? <code key={i}>{p.slice(1, -1)}</code> : p));

export function summary(s: Step, d: ActionDef): ReactNode[] {
  const val = (n: string) => s.params[n] ?? d.params.find(p => p.name === n)?.default ?? '';
  const out: ReactNode[] = [];
  for (const p of d.params) {
    const v = veil(p.name, val(p.name));
    // Defaults are noise, except for what an action cannot be understood without.
    if (!v || !isActive(p, val) || (p.name === 'seconds' && v === '0' && p.default === '0') || p.type === 'bool' || (p.type !== 'enum' && (!p.required || p.name === 'timeout') && v === p.default) || (p.type === 'enum' && v === p.default && !['op', 'operator'].includes(p.name))) continue;
    const o = p.options?.find(x => x.value === v);
    out.push(<span key={p.name} className={o ? 'opt' : ''}>{o ? t(o.de, o.en) : p.name === 'timeout' ? t('höchstens ', 'up to ') + v + ' s' : p.name === 'seconds' && !isNaN(+v) ? v.replace('.', t(',', '.')) + ' s' : rich(v.length > 140 ? v.slice(0, 140) + '…' : v)}</span>);
    if (out.length === 4) break;
  }
  return out;
}

const StepRow = memo(function StepRow({ r, sel, lone }: { r: Row; sel: boolean; lone: boolean }) {
  const s = r.step, d = useStore(x => x.defs[s.action]);
  const issue = useStore(x => x.issues.find(i => i.stepId === s.id && i.level === 'error') ?? x.issues.find(i => i.stepId === s.id));
  const now = useStore(x => (x.run?.current === s.id && x.run.flow === x.doc?.flow.name ? x.run.state : null));
  const failed = useStore(x => x.result?.errorStep === s.id && !x.result.ok);
  const ms = useStore(x => x.times[s.id]), broken = useStore(x => x.breaks.has(s.id)), closed = useStore(x => x.closed.has(s.id));
  const block = holds(d?.shape), kids = s.children?.length ?? 0;
  const outs = d?.outputs.map(o => s.outputs?.[o.name] || o.name) ?? [];
  const cls = ['row', sel && 'sel', lone && 'lone', s.disabled && 'off', now, failed && 'failed', d?.shape === 'comment' && 'comment'].filter(Boolean).join(' ');

  const select = (e: { ctrlKey: boolean; shiftKey: boolean }) => {
    const st = useStore.getState();
    if (e.shiftKey && st.sel.length) {
      const ids = rows(stepsOf(st), shapeOf, st.closed).filter(x => x.kind === 'step').map(x => x.step.id);
      set({ sel: span(ids, st.sel[0], s.id) });
    } else if (e.ctrlKey) set({ sel: st.sel.includes(s.id) ? st.sel.filter(x => x !== s.id) : [...st.sel, s.id], side: 'step' });
    else set({ sel: [s.id], side: 'step' });
  };
  return (
    <div id={'s-' + s.id} className={cls} role="treeitem" aria-level={r.depth + 1} aria-selected={sel} aria-expanded={block ? !closed : undefined} data-row="step" data-tour="row" data-step={s.id} data-parent={r.loc.parent ?? ''} data-index={r.loc.index} data-pad={40 + r.depth * 24} data-open={block && !closed ? 1 : undefined} data-branch={isBranch(d?.shape) ? 1 : undefined} style={{ '--d': r.depth } as React.CSSProperties}
      onPointerDown={e => {
        if ((e.target as HTMLElement).closest('button')) return;
        const st = useStore.getState(), plain = !e.ctrlKey && !e.shiftKey, was = st.sel.includes(s.id);
        document.getElementById('steps')?.focus({ preventScroll: true });
        if (e.button === 0 && (!plain || !was)) select(e);
        press(e, () => { const ids = useStore.getState().sel.includes(s.id) ? useStore.getState().sel : [s.id]; return { ids, title: d ? tx(d.name) : s.action, icon: <ActionIcon def={d} small />, count: ids.length }; },
          { tap: () => plain && was && select(e), drop: (to, l) => moveSteps(l.ids!, to) });
      }}
      onContextMenu={e => { e.preventDefault(); if (!sel) set({ sel: [s.id], side: 'step' }); menuAt({ x: e.clientX, y: e.clientY }, stepMenu(s.id)); }}>
      <button type="button" data-tour="line" className={'line' + (broken ? ' break' : '')} tabIndex={-1} aria-label={t('Haltepunkt', 'Breakpoint')} title={t('Haltepunkt (F9)', 'Breakpoint (F9)')} onClick={() => toggleBreak(s.id)}>{r.line}</button>
      <div className="body">
        {block && <button type="button" tabIndex={-1} className={'fold' + (closed ? '' : ' open')} aria-label={closed ? t('Aufklappen', 'Expand') : t('Zuklappen', 'Collapse')} onClick={() => fold(s.id)}><ChevronRight /></button>}
        <ActionIcon def={d} />
        <div className="what">
          <b>{d ? tx(d.name) : s.action}</b>
          <span className="sum">{d && summary(s, d)}{outs.length > 0 && <span className="outs">→ {outs.map(o => <code key={o}>{o}</code>)}</span>}{block && closed && kids > 0 && <span className="opt">{t(`${kids} ${kids === 1 ? 'Aktion' : 'Aktionen'}`, `${kids} ${kids === 1 ? 'action' : 'actions'}`)}</span>}</span>
        </div>
        {ms !== undefined && !now && <span className="ms">{secs(ms)}</span>}
        {issue && <span className={'warnicon ' + issue.level} title={issue.message}><TriangleAlert /></span>}
      </div>
    </div>
  );
});

function fold(id: string) {
  const s = useStore.getState(), closed = new Set(s.closed);
  if (closed.delete(id)) return set({ closed });
  // What is hidden stays not selected, otherwise Del would remove something out of sight.
  const inner = new Set(all(find(stepsOf(s), id)?.step.children ?? []).map(x => x.id));
  set({ closed: closed.add(id), ...(s.sel.some(i => inner.has(i)) && { sel: [...new Set(s.sel.map(i => (inner.has(i) ? id : i)))] }) });
}

function stepMenu(id: string) {
  const s = useStore.getState(), off = s.sel.every(i => all(stepsOf(s)).find(x => x.id === i)?.disabled);
  return [
    { label: t('Ab hier ausführen', 'Run from here'), icon: CirclePlay, keys: 'Alt+F5', disabled: !!s.run, run: () => void start({ startAt: id }) },
    { label: s.breaks.has(id) ? t('Haltepunkt entfernen', 'Remove breakpoint') : t('Haltepunkt setzen', 'Set breakpoint'), icon: CircleDot, keys: 'F9', run: () => toggleBreak(id) },
    null,
    { label: t('Ausschneiden', 'Cut'), icon: Scissors, keys: t('Strg+X', 'Ctrl+X'), run: () => clip('cut') },
    { label: t('Kopieren', 'Copy'), icon: ClipboardCopy, keys: t('Strg+C', 'Ctrl+C'), run: () => clip('copy') },
    { label: t('Einfügen', 'Paste'), icon: ClipboardPaste, keys: t('Strg+V', 'Ctrl+V'), run: () => clip('paste') },
    { label: t('Duplizieren', 'Duplicate'), icon: CopyPlus, keys: t('Strg+D', 'Ctrl+D'), run: () => duplicateSteps() },
    { label: off ? t('Aktivieren', 'Enable') : t('Deaktivieren', 'Disable'), icon: off ? Eye : EyeOff, keys: t('Strg+E', 'Ctrl+E'), run: () => toggleSteps() },
    null,
    { label: t('Löschen', 'Delete'), icon: Trash2, keys: t('Entf', 'Del'), bad: true, run: () => deleteSteps() },
  ];
}
export function clip(what: 'copy' | 'cut' | 'paste') {
  document.getElementById('steps')?.focus({ preventScroll: true });
  if (what !== 'paste') { document.execCommand(what); return; }
  navigator.clipboard.readText().then(x => { if (!paste(x)) toast(t('In der Zwischenablage sind keine Aktionen.', 'The clipboard holds no actions.')); }, () => toast(t('Bitte Strg+V verwenden.', 'Please use Ctrl+V.')));
}

function branch(r: Row, action: string) {
  const f = r.loc, s: Step = { id: newId(), action, params: {} };
  edit(l => insert(l, { parent: f.parent, index: f.index + 1 }, [s]));
  set({ sel: [s.id], side: 'step' });
}

export function Steps() {
  const steps = useStore(stepsOf), sel = useStore(s => s.sel), closed = useStore(s => s.closed);
  const list = useMemo(() => rows(steps, shapeOf, closed), [steps, closed]);
  const chosen = useMemo(() => new Set(sel), [sel]);

  const key = (e: KeyboardEvent) => {
    if (e.target !== e.currentTarget) return;
    const ids = list.filter(r => r.kind === 'step').map(r => r.step.id), i = ids.indexOf(sel.at(-1) ?? '');
    const go = (n: number) => { e.preventDefault(); const id = ids[Math.max(0, Math.min(ids.length - 1, n))]; if (!id) return; set({ sel: e.shiftKey && sel.length ? span(ids, sel[0], id) : [id], side: 'step' }); reveal(id); };
    const r = list.find(x => x.kind === 'step' && x.step.id === ids[i]), block = r && holds(shapeOf(r.step.action));
    if (e.altKey && (e.key === 'ArrowUp' || e.key === 'ArrowDown')) { e.preventDefault(); nudge(e.key === 'ArrowUp' ? -1 : 1); if (sel[0]) reveal(sel[0]); }
    else if (e.key === 'ArrowDown') go(i + 1);
    else if (e.key === 'ArrowUp') go(i < 0 ? ids.length - 1 : i - 1);
    else if (e.key === 'Home') go(0);
    else if (e.key === 'End') go(ids.length - 1);
    else if (e.key === 'ArrowLeft' && r) { e.preventDefault(); if (block && !closed.has(r.step.id)) fold(r.step.id); else if (r.loc.parent) go(ids.indexOf(r.loc.parent)); }
    else if (e.key === 'ArrowRight' && block) { e.preventDefault(); if (closed.has(r.step.id)) fold(r.step.id); else go(i + 1); }
    else if (e.key === 'Delete' || e.key === 'Backspace') { e.preventDefault(); deleteSteps(); }
    else if (e.key === ' ' && ids[i]) { e.preventDefault(); toggleSteps(); }
    else if (e.key === 'Enter' && ids[i]) { e.preventDefault(); document.querySelector<HTMLElement>('.side.right .field :is(input, textarea, select, .toggle)')?.focus(); }
    else if (e.key === 'Escape') set({ sel: [] });
  };
  return (
    <div id="steps" className="steps" role="tree" aria-multiselectable aria-label={t('Ablauf', 'Steps')} aria-activedescendant={sel.at(-1) && 's-' + sel.at(-1)} tabIndex={0} onKeyDown={key} onPointerDown={e => { if (e.target === e.currentTarget && e.button === 0) set({ sel: [] }); }}>
      {list.map(r => r.kind === 'step' ? <StepRow key={r.step.id} r={r} sel={chosen.has(r.step.id)} lone={chosen.size === 1} />
        : r.kind === 'empty' ? <div key={r.step.id + 'e'} className="hole" data-row="empty" data-parent={r.step.id} data-index={0} data-pad={40 + r.depth * 24} style={{ '--d': r.depth } as React.CSSProperties}><span>{t('Aktionen hierher ziehen', 'Drag actions here')}</span></div>
        : <div key={r.step.id + 'x'} className="end" data-row="end" data-step={r.step.id} data-parent={r.loc.parent ?? ''} data-index={r.loc.index} data-kids={r.step.children?.length ?? 0} data-last={r.last ? 1 : undefined} data-pad={40 + r.depth * 24} style={{ '--d': r.depth } as React.CSSProperties}>
          <i />{r.last && ['if', 'elseIf'].includes(shapeOf(r.step.action)!) && <button type="button" tabIndex={-1} onClick={() => branch(r, 'if.else')}><Plus />{t('Sonst', 'Else')}</button>}
          {shapeOf(r.step.action) === 'switch' && <button type="button" tabIndex={-1} onClick={() => addAction('if.case', { parent: r.step.id, index: r.step.children?.length ?? 0 })}><Plus />{t('Fall', 'Case')}</button>}
        </div>)}
      {!list.length && <div className="blank"><h2>{t('Womit soll der Flow beginnen?', 'How should the flow start?')}</h2><p>{t('Zieh eine Aktion hierher oder drück', 'Drag an action here or press')} <kbd>{t('Strg+K', 'Ctrl+K')}</kbd></p></div>}
    </div>
  );
}
