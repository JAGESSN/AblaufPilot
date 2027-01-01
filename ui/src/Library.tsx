import { ChevronRight, Search, X } from 'lucide-react';
import { useDeferredValue, useMemo, useRef, useState } from 'react';
import { press } from './drag';
import { search } from './search';
import { addAction, t, tx, useStore } from './store';
import type { ActionDef } from './types';
import { ActionIcon, GroupIcon, Segments } from './ui';

function Item({ d }: { d: ActionDef }) {
  return (
    <button type="button" className="action" title={tx(d.about) + '\n' + t('Doppelklick oder ziehen zum Einfügen', 'Double-click or drag to insert')}
      onPointerDown={e => press(e, () => ({ action: d.id, title: tx(d.name), icon: <ActionIcon def={d} small />, count: 1 }), { drop: to => addAction(d.id, to) })}
      onDoubleClick={() => addAction(d.id)} onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); addAction(d.id); } }}>
      <ActionIcon def={d} small /><span>{tx(d.name)}</span>
    </button>
  );
}

export function Library() {
  const { list, groups } = useStore();
  const [q, setQ] = useState(''), dq = useDeferredValue(q);
  const [open, setOpen] = useState<Set<string>>(new Set(['if', 'loop']));
  // SAP GUI and Fiori are two groups, but one subject.
  const [sap, setSap] = useState<'sap' | 'fiori'>('sap');
  const input = useRef<HTMLInputElement>(null);
  const names = useMemo(() => Object.fromEntries(groups.map(g => [g.id, g.name.de + ' ' + g.name.en])), [groups]);
  const hits = useMemo(() => (dq.trim() ? search(dq, list, d => tx(d.name), d => `${d.name.de} ${d.name.en} ${d.keywords} ${names[d.group]} ${tx(d.about)}`) : null), [dq, list]);
  const flip = (id: string) => setOpen(o => { const n = new Set(o); if (!n.delete(id)) n.add(id); return n; });
  return (
    <aside className="side left" aria-label={t('Aktionen', 'Actions')}>
      <div className="search" data-tour="search"><Search /><input id="action-search" ref={input} value={q} placeholder={t('Aktion suchen', 'Search actions')} aria-label={t('Aktion suchen', 'Search actions')} spellCheck={false} onChange={e => setQ(e.target.value)}
        onKeyDown={e => { if (e.key === 'Enter' && hits?.[0]) addAction(hits[0].id); if (e.key === 'Escape') { setQ(''); input.current?.blur(); } }} />
        {q && <button type="button" className="clear" aria-label={t('Suche leeren', 'Clear search')} onClick={() => { setQ(''); input.current?.focus(); }}><X /></button>}</div>
      <div className="scroll">
        {hits ? (hits.length ? hits.map(d => <Item key={d.id} d={d} />) : <p className="none">{t('Keine passende Aktion.', 'No matching action.')}</p>) : groups.filter(g => g.id !== 'fiori').map(g => (
          <section key={g.id}>
            <button type="button" className="group" aria-expanded={open.has(g.id)} onClick={() => flip(g.id)}><GroupIcon group={g.id} small /><span>{g.id === 'sap' ? 'SAP' : tx(g.name)}</span><ChevronRight className="chev" /></button>
            {open.has(g.id) && <div className="items">{g.id === 'sap' && <Segments label="SAP" value={sap} set={setSap} items={[['sap', 'SAP GUI'], ['fiori', 'Fiori']]} />}{list.filter(d => d.group === (g.id === 'sap' ? sap : g.id)).map(d => <Item key={d.id} d={d} />)}</div>}
          </section>
        ))}
      </div>
    </aside>
  );
}
