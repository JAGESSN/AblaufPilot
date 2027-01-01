import type { ReactNode } from 'react';

/** Just the Markdown the manual uses: paragraphs, lists, tables, notes, code, pictures. Text becomes elements, never HTML. */
export type Block =
  | { k: 'p'; text: string } | { k: 'note'; kind: 'tip' | 'note' | 'warning'; text: string } | { k: 'code'; text: string } | { k: 'img'; alt: string; src: string }
  | { k: 'ul' | 'ol'; items: string[] } | { k: 'table'; head: string[]; rows: string[][] };

export function blocks(md: string): Block[] {
  const l = md.split('\n'), r: Block[] = [];
  const cells = (s: string) => s.trim().replace(/^\||\|$/g, '').split('|').map(x => x.trim());
  for (let i = 0; i < l.length;) {
    const s = l[i];
    if (!s.trim()) { i++; continue; }
    if (s.startsWith('```')) { const at = i + 1; while (++i < l.length && !l[i].startsWith('```')); r.push({ k: 'code', text: l.slice(at, i).join('\n') }); i++; continue; }
    const img = /^!\[([^\]]*)\]\(([^)]+)\)$/.exec(s.trim());
    if (img) { r.push({ k: 'img', alt: img[1], src: img[2] }); i++; continue; }
    if (s.startsWith('|')) { const t: string[][] = []; while (l[i]?.startsWith('|')) t.push(cells(l[i++])); r.push({ k: 'table', head: t[0], rows: t.slice(2) }); continue; }
    if (s.startsWith('>')) { const t: string[] = []; while (l[i]?.startsWith('>')) t.push(l[i++].replace(/^>\s?/, '')); const as = /^\[!(TIP|NOTE|WARNING)\]$/.exec(t[0]); r.push({ k: 'note', kind: (as?.[1].toLowerCase() ?? 'note') as 'note', text: t.slice(as ? 1 : 0).join(' ') }); continue; }
    const m = /^(- |\d+\. )/.exec(s);
    if (m) {
      const items: string[] = [], again = m[1] === '- ' ? /^- / : /^\d+\. /;
      while (i < l.length && l[i].trim() && (again.test(l[i]) || /^\s/.test(l[i]))) { if (again.test(l[i])) items.push(l[i].replace(again, '')); else items[items.length - 1] += ' ' + l[i].trim(); i++; }
      r.push({ k: m[1] === '- ' ? 'ul' : 'ol', items }); continue;
    }
    const t = [s]; while (++i < l.length && l[i].trim() && !/^(- |\d+\. |>|\||```|!\[)/.test(l[i])) t.push(l[i]);
    r.push({ k: 'p', text: t.join(' ') });
  }
  return r;
}
const KEY = '(?:F\\d{1,2}|Esc|Entf|Del|Pos1|Home|Ende|End|Leertaste|Space|Eingabe|Enter|Tab|Pfeil (?:hoch|runter|links|rechts)|(?:Arrow )?(?:Up|Down|Left|Right)|[A-Z0-9])', HELD = '(?:Strg|Ctrl|Umschalt|Shift|Alt|Win|AltGr)';
/** Keys look like keys: `F5` and `Strg+Z`, but not `A`, which may be a column. */
export const keys = (s: string) => (s.length > 1 && new RegExp(`^(?:${HELD}\\+)*${KEY}$`).test(s) && !/^\d+$/.test(s)) || new RegExp(`^${HELD}$`).test(s) ? s.split('+') : null;
export function inline(s: string, link: (to: string, text: ReactNode, key: number) => ReactNode): ReactNode[] {
  const r: ReactNode[] = []; let at = 0, key = 0;
  for (const m of s.matchAll(/`([^`]+)`|\*\*(.+?)\*\*|\[([^\]]+)\]\(([^)]+)\)/g)) {
    if (m.index > at) r.push(s.slice(at, m.index));
    const k = m[1] !== undefined && keys(m[1]);
    r.push(k ? <span className="keys" key={key++}>{k.map((x, i) => <kbd key={i}>{x}</kbd>)}</span> : m[1] !== undefined ? <code key={key++}>{m[1]}</code> : m[2] !== undefined ? <b key={key++}>{inline(m[2], link)}</b> : link(m[4], inline(m[3], link), key++));
    at = m.index + m[0].length;
  }
  if (at < s.length) r.push(s.slice(at));
  return r;
}
/** What a search or a screen reader summary needs: the words without the signs. */
export const plainText = (md: string) => md.replace(/^> \[!\w+\]$/gm, '').replace(/!?\[([^\]]*)\]\([^)]+\)/g, '$1').replace(/[*`>|#]|^-+$/gm, ' ').replace(/\s+/g, ' ').trim();
