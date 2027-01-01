import { AppWindow, Braces, Building2, ChevronDown, CircleHelp, Crosshair, FolderOpen, Globe, PencilLine, Percent, Plus, ShieldAlert, Sparkles, Trash2 } from 'lucide-react';
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Assistant } from './Assistant';
import { WebStart } from './Designer';
import { change, editStep, pickElement, renameUses, ask, stepsOf, t, toast, toggleSteps, tx, useStore, variableNames, nameProblem, editFlow } from './store';
import { all, find, isActive, newId } from './tree';
import type { ErrorPolicy, FlowVar, ParamDef, Preview, Step, UiElement } from './types';
import { openHelp } from './Help';
import { ActionIcon, closePop, dropped, IconButton, menuAt, popAt, Toggle } from './ui';

const set = useStore.setState;

export function Field({ label, error, hint, children, id, tour }: { tour?: string; label: ReactNode; error?: string; hint?: ReactNode; children: ReactNode; id?: string }) {
  return <div data-tour={tour} className={'field' + (error ? ' bad' : '')}><label htmlFor={id}>{label}</label>{children}{error ? <p className="err">{error}</p> : hint ? <p className="hint">{hint}</p> : null}</div>;
}

/** Text with a button that puts a variable at the cursor. */
function Text({ id, value, set: put, rows, list, right, mono, placeholder }: { id: string; value: string; set: (v: string) => void; rows?: number; list?: string[]; right?: ReactNode; mono?: boolean; placeholder?: string }) {
  const ref = useRef<any>(null);
  const pick = (e: React.MouseEvent<HTMLButtonElement>) => {
    const d = useStore.getState().doc!, names = variableNames(d), at = ref.current.selectionStart ?? value.length, to = ref.current.selectionEnd ?? at;
    popAt(e.currentTarget, <VarPicker names={names} pick={n => { put(value.slice(0, at) + `%${n}%` + value.slice(to)); closePop(); requestAnimationFrame(() => { ref.current?.focus(); ref.current?.setSelectionRange(at + n.length + 2, at + n.length + 2); }); }} />, 240);
  };
  useEffect(() => { const x = ref.current; if (rows && x) { x.style.height = 'auto'; x.style.height = Math.min(420, x.scrollHeight + 2) + 'px'; } }, [value, rows]);
  const p = { id, ref, value, placeholder, spellCheck: false, autoComplete: 'off', className: mono ? 'mono' : '', onChange: (e: any) => put(e.target.value) };
  return (
    <div className="input">
      {rows ? <textarea rows={rows} {...p} /> : <input {...p} list={list && id + '-l'} />}
      {list && <datalist id={id + '-l'}>{list.map(x => <option key={x} value={x} />)}</datalist>}
      {right}<button type="button" className="mini" title={t('Variable einfügen', 'Insert variable')} aria-label={t('Variable einfügen', 'Insert variable')} onMouseDown={e => e.preventDefault()} onClick={pick}><Braces /></button>
    </div>
  );
}
function VarPicker({ names, pick }: { names: string[]; pick: (n: string) => void }) {
  const [q, setQ] = useState('');
  const hit = names.filter(n => n.toLowerCase().includes(q.toLowerCase()));
  return <div className="varpick"><input autoFocus value={q} placeholder={t('Variable suchen', 'Search variable')} spellCheck={false} onChange={e => setQ(e.target.value)} onKeyDown={e => { if (e.key === 'Enter' && hit[0]) { e.preventDefault(); pick(hit[0]); } }} />
    <div className="menu flat">{hit.map(n => <button key={n} type="button" onClick={() => pick(n)}><span /><span>{n}</span></button>)}{!hit.length && <p className="none">{t('Noch keine Variablen.', 'No variables yet.')}</p>}</div></div>;
}

function Param({ s, p, error }: { s: Step; p: ParamDef; error?: string }) {
  const doc = useStore(x => x.doc)!, flows = useStore(x => x.flows), id = 'f-' + s.id + p.name;
  const value = s.params[p.name] ?? p.default;
  // Fixed choices can become an expression, for example to take the value from a variable.
  const fixed = p.type === 'bool' || p.type === 'enum', [forced, setForced] = useState(false), expr = fixed && (forced || value.includes('%'));
  const [secrets, setSecrets] = useState<string[]>([]);
  useEffect(() => { if (p.type === 'credential') void ask<{ name: string }[]>('credentials').then(r => setSecrets(r?.map(x => x.name) ?? [])); }, [p.type]);
  const put = (v: string) => editStep(s.id, x => { const params = { ...x.params, [p.name]: v }; if (v === p.default) delete params[p.name]; return { ...x, params }; }, p.name);
  const label = <>{tx(p.label)}{p.required && !fixed ? null : fixed && <button type="button" className={'expr' + (expr ? ' on' : '')} title={t('Wert aus Variable', 'Value from variable')} aria-label={t('Wert aus Variable', 'Value from variable')} aria-pressed={expr} onClick={() => { if (expr) put(p.default); setForced(!expr); }}><Percent /></button>}</>;
  if (p.type === 'bool' && !expr) return <div className={'field line' + (error ? ' bad' : '')}><label>{label}</label><Toggle on={value === 'true'} set={v => put(String(v))} label={tx(p.label)} /></div>;
  if (p.type === 'enum' && !expr) return <Field label={label} error={error} id={id}><div className="input select"><select id={id} value={value} onChange={e => put(e.target.value)}>{!p.options!.some(o => o.value === value) && <option value={value} disabled>{value}</option>}{p.options!.map(o => <option key={o.value} value={o.value}>{t(o.de, o.en)}</option>)}</select><ChevronDown /></div></Field>;
  const list = p.type === 'subflow' ? doc.flow.subflows.map(x => x.name).filter(n => n !== 'Main') : p.type === 'flow' ? flows.map(f => f.name).filter(n => n !== doc.flow.name)
    : p.type === 'element' ? doc.elements.map(e => e.name) : p.type === 'credential' ? secrets : p.type === 'variable' ? variableNames(doc)
    : p.type === 'label' ? all(stepsOf(useStore.getState())).filter(x => x.action === 'flow.label').map(x => x.params.name ?? '') : undefined;
  const aim = p.type === 'element' ? async (e: React.MouseEvent<HTMLButtonElement>) => { const go = async (kind: UiElement['kind'], url = '') => { const n = await pickElement(kind, url); if (n) put(n); }; if (/^(browser|fiori)\./.test(s.action)) popAt(e.currentTarget, <WebStart go={url => void go('web', url)} />, 300); else await go(s.action.startsWith('sap.') ? 'sap' : 'desktop'); }
    : p.type === 'image' ? async () => { const f = await ask<string | null>('image.pick', { flow: doc.flow.name }); if (f) put(f); } : null;
  const pick = aim && <button type="button" className="mini" title={t('Auf dem Bildschirm zeigen', 'Point at it on screen')} aria-label={t('Auf dem Bildschirm zeigen', 'Point at it on screen')} onClick={e => void aim(e)}><Crosshair /></button>;
  const browse = ['file', 'folder', 'save', 'image'].includes(p.type) && <button type="button" className="mini" title={t('Auswählen', 'Browse')} aria-label={t('Auswählen', 'Browse')} onClick={async () => { const f = await ask<string | null>('pickPath', { type: p.type }); if (f) put(f.replaceAll('%', '%%')); }}><FolderOpen /></button>;
  return <Field tour={'param-' + p.name} label={label} error={error} id={id} hint={p.type === 'element' ? s.action.startsWith('fiori.') ? t('Beschriftung wie in SAP, Name eines UI-Elements oder Selektor', 'Label as shown in SAP, name of a UI element or a selector') : s.action.startsWith('sap.') ? t('Name eines UI-Elements oder Kennung des SAP-Felds', 'Name of a UI element or ID of the SAP field') : t('Name eines UI-Elements oder Selektor', 'Name of a UI element or a selector') : p.type === 'key' ? t('Sondertasten in Klammern, z. B. {Ctrl}c', 'Special keys in braces, e.g. {Ctrl}c') : undefined}>
    <Text id={id} value={value} set={v => { if (fixed) setForced(true); put(v); }} rows={p.type === 'multiline' ? 3 : p.type === 'code' ? 8 : undefined} mono={p.type === 'code'} list={list} right={<>{pick}{browse}</>} /></Field>;
}

const NEVER: ErrorPolicy = { retries: 0, retryDelay: 2, mode: 'stop' };
function OnError({ s }: { s: Step }) {
  // "1." on the way to "1.5" is no number yet, so the field keeps it and nothing is stored.
  const [half, setHalf] = useState(false);
  // Without retries the policy is not stored, but the delay should survive retyping the number.
  const delay = useRef(NEVER.retryDelay); if (s.onError) delay.current = s.onError.retryDelay;
  const none = { ...NEVER, retryDelay: delay.current }, e = s.onError ?? none, doc = useStore(x => x.doc)!, [open, setOpen] = useState(!!s.onError);
  const put = (p: Partial<ErrorPolicy>, key = '') => editStep(s.id, x => { const n = { ...(x.onError ?? none), ...p }; const { onError: _, ...r } = x; return n.mode === 'stop' && !n.retries ? r : { ...r, onError: n }; }, key);
  const targets = e.mode === 'goto' ? all(stepsOf(useStore.getState())).filter(x => x.action === 'flow.label').map(x => x.params.name ?? '') : doc.flow.subflows.map(x => x.name).filter(n => n !== 'Main');
  return (
    <section className="fold-box">
      <button type="button" className="fold-head" aria-expanded={open} onClick={() => setOpen(!open)}><ShieldAlert />{t('Bei Fehler', 'On error')}<span>{s.onError ? t('angepasst', 'customised') : t('Flow anhalten', 'Stop flow')}</span><ChevronDown className="chev" /></button>
      {open && <div className="fold-body">
        <Field label={t('Dann', 'Then')}><div className="input select"><select value={e.mode} aria-label={t('Bei Fehler', 'On error')} onChange={x => put({ mode: x.target.value as ErrorPolicy['mode'], target: undefined })}>
          <option value="stop">{t('Flow anhalten', 'Stop flow')}</option><option value="continue">{t('Mit nächster Aktion weitermachen', 'Continue with next action')}</option><option value="goto">{t('Zu Sprungmarke gehen', 'Go to label')}</option><option value="subflow">{t('Subflow ausführen', 'Run subflow')}</option></select><ChevronDown /></div></Field>
        {(e.mode === 'goto' || e.mode === 'subflow') && <Field label={t('Ziel', 'Target')}><div className="input select"><select value={e.target ?? ''} aria-label={t('Ziel', 'Target')} onChange={x => put({ target: x.target.value })}><option value="" disabled>{t('Auswählen', 'Choose')}</option>{e.target && !targets.includes(e.target) && <option disabled>{e.target}</option>}{targets.map(n => <option key={n}>{n}</option>)}</select><ChevronDown /></div></Field>}
        <div className="pair"><Field label={t('Wiederholen', 'Retries')}><input type="number" min={0} max={100} value={e.retries} aria-label={t('Wiederholen', 'Retries')} onChange={x => put({ retries: Math.max(0, Math.min(100, +x.target.value || 0)) }, 'retries')} /></Field>
          <Field label={t('Abstand (s)', 'Delay (s)')}><input type="number" min={0} step={0.5} value={half ? '' : e.retryDelay} aria-label={t('Abstand (s)', 'Delay (s)')} disabled={!e.retries} onBlur={() => setHalf(false)} onChange={x => { setHalf(x.target.validity.badInput); if (!x.target.validity.badInput) put({ retryDelay: Math.max(0, +x.target.value || 0) }, 'delay'); }} /></Field></div>
      </div>}
    </section>
  );
}

function StepPanel() {
  const { sel, defs, issues } = useStore(), steps = useStore(stepsOf);
  if (sel.length > 1) return <div className="quiet"><h3>{t(`${sel.length} Aktionen ausgewählt`, `${sel.length} actions selected`)}</h3><p>{t('Ziehen verschiebt alle zusammen.', 'Drag to move them together.')}</p></div>;
  const s = sel[0] && find(steps, sel[0])?.step;
  if (!s) return <div className="quiet"><p>{t('Wähl eine Aktion, um sie hier einzustellen.', 'Select an action to edit it here.')}</p></div>;
  const d = defs[s.action], mine = issues.filter(i => i.stepId === s.id), val = (n: string) => s.params[n] ?? d.params.find(p => p.name === n)?.default ?? '';
  const free = mine.filter(i => !i.param);
  return (
    <div className="form" key={s.id}>
      <header><ActionIcon def={d} /><h3 className="grow">{d ? tx(d.name) : s.action}</h3>{d && <IconButton icon={CircleHelp} label={t('Hilfe zu dieser Aktion', 'Help on this action')} keys="F1" onClick={() => void openHelp(d.id)} />}</header>
      {d && <p className="about">{tx(d.about)}</p>}
      {free.map((i, n) => <p key={n} className="err box">{i.message}</p>)}
      {s.disabled && <p className="note">{t('Deaktiviert, wird übersprungen.', 'Disabled, will be skipped.')} <button type="button" className="link" onClick={() => toggleSteps([s.id])}>{t('Aktivieren', 'Enable')}</button></p>}
      {d?.params.filter(p => isActive(p, val)).map(p => <Param key={p.name} s={s} p={p} error={mine.find(i => i.param === p.name)?.message} />)}
      {!!d?.outputs.length && <section><h4>{t('Ergebnis speichern in', 'Save result in')}</h4>{d.outputs.map(o => (
        <Field key={o.name} label={tx(o.label)} id={'o-' + o.name}><div className="input"><input id={'o-' + o.name} value={s.outputs?.[o.name] ?? o.name} spellCheck={false} onChange={e => editStep(s.id, x => { const outputs = { ...x.outputs, [o.name]: e.target.value }; if (e.target.value === o.name) delete outputs[o.name]; const { outputs: _, ...r } = x; return Object.keys(outputs).length ? { ...r, outputs } : r; }, 'out' + o.name)} /></div></Field>))}</section>}
      {d && !['comment', 'label', 'region', 'else', 'default', 'onError'].includes(d.shape) && <OnError s={s} />}
    </div>
  );
}

// ---- variables
export function Value({ v }: { v: Preview }) {
  return <div className="value"><p>{v.type} · {v.rows ? v.text : ''}</p>{v.rows ? <div className="grid"><table>{v.columns && <thead><tr><th />{v.columns.map((c, i) => <th key={i}>{c}</th>)}</tr></thead>}<tbody>{v.rows.map((r, i) => <tr key={i}><th>{i}</th>{r.map((c, j) => <td key={j}>{c}</td>)}</tr>)}</tbody></table></div> : <pre>{v.text}</pre>}
    {v.rows && v.total! > v.rows.length && <p>{t(`Die ersten ${v.rows.length} von ${v.total}`, `First ${v.rows.length} of ${v.total}`)}</p>}</div>;
}
function VarForm({ i }: { i: number }) {
  const v = useStore(s => s.doc?.flow.variables[i]), wrong = useStore(s => nameProblem(s.doc?.flow.variables ?? [], i));
  if (!v) return null;
  const put = (p: Partial<FlowVar>, key = '') => editFlow({ variables: useStore.getState().doc!.flow.variables.map((x, n) => (n === i ? { ...x, ...p } : x)) }, key && 'v' + i + key);
  return (
    <div className="form pad">
      <Field label={t('Name', 'Name')} error={wrong} id="v-name"><input id="v-name" autoFocus value={v.name} spellCheck={false} onChange={e => put({ name: e.target.value.replace(/[^\p{L}\p{N}_]/gu, '') }, 'name')} /></Field>
      <Field label={t('Richtung', 'Direction')} id="v-dir"><div className="input select"><select id="v-dir" value={v.direction} onChange={e => put({ direction: e.target.value as FlowVar['direction'] })}><option value="in">{t('Eingabe', 'Input')}</option><option value="out">{t('Ausgabe', 'Output')}</option><option value="inout">{t('Eingabe und Ausgabe', 'Input and output')}</option></select><ChevronDown /></div></Field>
      {v.direction !== 'out' && <Field label={t('Standardwert', 'Default value')} id="v-def"><input id="v-def" value={v.default} type={v.sensitive ? 'password' : 'text'} spellCheck={false} onChange={e => put({ default: e.target.value }, 'def')} /></Field>}
      <div className="field line"><label>{t('Vertraulich', 'Sensitive')}</label><Toggle on={v.sensitive} set={x => put({ sensitive: x })} label={t('Vertraulich', 'Sensitive')} /></div>
      {v.sensitive && v.default && <p className="note">{t('Der Standardwert steht lesbar in der Flow-Datei. Für Kennwörter besser Zugangsdaten nutzen.', 'The default is readable in the flow file. Use credentials for passwords.')}</p>}
      <button type="button" className="text bad" onClick={() => { closePop(); editFlow({ variables: useStore.getState().doc!.flow.variables.filter((_, n) => n !== i) }); }}><Trash2 />{t('Entfernen', 'Remove')}</button>
    </div>
  );
}
function VarsPanel() {
  const { doc, vars } = useStore();
  const own = doc!.flow.variables, names = variableNames(doc!).filter(n => !own.some(v => v.name.toLowerCase() === n.toLowerCase())), extra = Object.keys(vars).filter(n => ![...names, ...own.map(v => v.name)].some(x => x.toLowerCase() === n.toLowerCase()));
  const val = (n: string) => vars[n] ?? Object.entries(vars).find(([k]) => k.toLowerCase() === n.toLowerCase())?.[1];
  const row = (n: string, open?: (e: React.MouseEvent<HTMLButtonElement>) => void, mark?: string, key = n) => { const v = val(n); return (
    <button key={key} type="button" className="var" onClick={e => (open && !v ? open(e) : v && popAt(e.currentTarget, <Value v={v} />, 420))} onContextMenu={e => { if (open) { e.preventDefault(); open(e as any); } }}><code>{n}</code>{mark && <small>{mark}</small>}<span>{v?.text ?? ''}</span></button>); };
  const mark = { in: t('Eingabe', 'Input'), out: t('Ausgabe', 'Output'), inout: t('Ein/Aus', 'In/out') };
  return (
    <div className="form">
      <header className="tight"><h4>{t('Ein- und Ausgaben', 'Inputs and outputs')}</h4><IconButton icon={Plus} label={t('Hinzufügen', 'Add')} onClick={e => {
        const el = e.currentTarget, n = own.length; let i = 1; const taken = variableNames(doc!).map(x => x.toLowerCase()); while (taken.includes('eingabe' + i) || taken.includes('input' + i)) i++;
        editFlow({ variables: [...own, { name: t('Eingabe', 'Input') + i, direction: 'in', default: '', description: '', sensitive: false }] }); popAt(el, <VarForm i={n} />, 280); }} /></header>
      {own.map((v, i) => row(v.name, e => popAt(e.currentTarget, <VarForm i={i} />, 280), mark[v.direction], 'v' + i))}
      {!own.length && <p className="none">{t('Werte, die der Flow von außen bekommt oder zurückgibt.', 'Values the flow receives or returns.')}</p>}
      <h4>{t('Variablen im Flow', 'Flow variables')}</h4>
      {[...names, ...extra].map(n => row(n))}
      {!names.length && !extra.length && <p className="none">{t('Entstehen automatisch, sobald eine Aktion ein Ergebnis speichert.', 'Appear as soon as an action saves a result.')}</p>}
    </div>
  );
}

// ---- UI elements
function ElementForm({ id }: { id: string }) {
  const e = useStore(s => s.doc?.elements.find(x => x.id === id));
  const [name, setName] = useState(e?.name ?? '');
  useEffect(() => setName(e?.name ?? ''), [e?.name]);
  if (!e) return null;
  const put = (p: Partial<UiElement>, key = '') => change(d => ({ ...d, elements: d.elements.map(x => (x.id === id ? { ...x, ...p } : x)) }), key && id + key);
  const rename = () => {
    const to = name.trim();
    if (dropped || !to || to === e.name) return setName(e.name);
    if (useStore.getState().doc!.elements.some(x => x.id !== id && x.name.toLowerCase() === to.toLowerCase())) { toast(t(`„${to}“ gibt es schon.`, `"${to}" already exists.`), true); return setName(e.name); }
    change(d => { const r = renameUses('element', e.name, to, d); return { ...r, elements: r.elements.map(x => (x.id === id ? { ...x, name: to } : x)) }; });
  };
  return (
    <div className="form pad">
      <Field label={t('Name', 'Name')} id="e-name"><input id="e-name" autoFocus data-own value={name} onChange={x => setName(x.target.value)} onBlur={rename} onKeyDown={x => { if (x.key === 'Enter') rename(); }} /></Field>
      <Field label={t('Art', 'Kind')} id="e-kind"><div className="input select"><select id="e-kind" value={e.kind} onChange={x => put({ kind: x.target.value as UiElement['kind'] })}><option value="desktop">{t('Windows-Programm', 'Windows app')}</option><option value="web">{t('Webseite', 'Web page')}</option><option value="sap">SAP GUI</option></select><ChevronDown /></div></Field>
      <Field label={e.kind === 'sap' ? t('Kennung in SAP', 'ID in SAP') : t('Selektor', 'Selector')} id="e-sel"><textarea id="e-sel" className="mono" rows={4} value={e.selector} spellCheck={false} onChange={x => put({ selector: x.target.value }, 'sel')} /></Field>
      <button type="button" className="text" onClick={x => (e.kind === 'web' ? popAt(x.currentTarget, <WebStart go={url => void pickElement('web', url, id)} />, 300) : void pickElement(e.kind, '', id))}><Crosshair />{t('Neu auswählen', 'Pick again')}</button>
      <button type="button" className="text bad" onClick={() => { closePop(); change(d => ({ ...d, elements: d.elements.filter(x => x.id !== id) })); }}><Trash2 />{t('Entfernen', 'Remove')}</button>
    </div>
  );
}
function ElementsPanel() {
  const els = useStore(s => s.doc!.elements);
  const add = (el: HTMLElement) => {
    let i = els.length + 1; while (els.some(e => e.name === 'Element ' + i)) i++;
    const id = newId();
    change(d => ({ ...d, elements: [...d.elements, { id, name: 'Element ' + i, kind: 'desktop', selector: '' }] }));
    popAt(el, <ElementForm id={id} />, 340);
  };
  return (
    <div className="form">
      <header className="tight"><h4>{t('UI-Elemente', 'UI elements')}</h4><IconButton tour="element-add" icon={Plus} label={t('Hinzufügen', 'Add')} onClick={e => { const at = e.currentTarget; menuAt(at, [{ label: t('In einem Programm zeigen', 'Point at it in an app'), icon: AppWindow, tour: 'element-app', run: () => void pickElement('desktop') }, { label: t('Auf einer Webseite zeigen', 'Point at it on a web page'), icon: Globe, run: () => popAt(at, <WebStart go={url => void pickElement('web', url)} />, 300) }, { label: t('In SAP GUI zeigen', 'Point at it in SAP GUI'), icon: Building2, run: () => void pickElement('sap') }, { label: t('Selbst schreiben', 'Write it yourself'), icon: PencilLine, run: () => add(at) }]); }} /></header>
      {els.map(e => <button key={e.id} type="button" data-tour="element" className="var" onClick={x => popAt(x.currentTarget, <ElementForm id={e.id} />, 340)}><b>{e.name}</b><small>{e.kind === 'web' ? 'Web' : e.kind === 'sap' ? 'SAP' : 'Windows'}</small><span>{e.selector}</span></button>)}
      {!els.length && <p className="none">{t('Knöpfe und Felder, die der Flow bedienen soll.', 'Buttons and fields the flow should use.')}</p>}
    </div>
  );
}

export function Inspector() {
  const side = useStore(s => s.side);
  const tab = (id: typeof side, text: string) => <button type="button" role="tab" data-tour={'tab-' + id} aria-selected={side === id} onClick={() => set({ side: id })}>{text}</button>;
  return (
    <aside className="side right">
      <div className="tabs" role="tablist">{tab('step', t('Aktion', 'Action'))}{tab('vars', t('Variablen', 'Variables'))}{tab('elements', t('Elemente', 'Elements'))}<button type="button" role="tab" className="ai" aria-selected={side === 'ai'} aria-label={t('Assistent', 'Assistant')} title={t('Assistent', 'Assistant')} onClick={() => set({ side: 'ai' })}><Sparkles /></button></div>
      {side === 'ai' ? <Assistant /> : <div className="scroll" role="tabpanel">{side === 'step' ? <StepPanel /> : side === 'vars' ? <VarsPanel /> : <ElementsPanel />}</div>}
    </aside>
  );
}
