const plain = (s: string) => s.toLowerCase().normalize('NFD').replace(/\p{M}/gu, '').replaceAll('ß', 'ss');

/** Every word must occur. Hits in the title count more than hits in the extra words. */
export function search<T>(query: string, items: T[], title: (i: T) => string, extra: (i: T) => string = () => ''): T[] {
  const words = plain(query).split(/\s+/).filter(Boolean);
  if (!words.length) return items;
  const hits: { i: T; n: number }[] = [];
  for (const i of items) {
    const a = plain(title(i)), b = plain(extra(i));
    let n = a === words.join(' ') ? 20 : 0;
    for (const w of words) {
      const at = a.indexOf(w);
      const s = at === 0 ? 10 : at > 0 ? (/[\s\-(/]/.test(a[at - 1]) ? 7 : 4) : (' ' + b).includes(' ' + w) ? 3 : b.includes(w) ? 1 : 0;
      if (!s) { n = -1; break; }
      n += s;
    }
    // "drucken" also finds "drücken", but behind the exact spelling.
    if (n > 0 && !words.every(w => (title(i) + ' ' + extra(i)).toLowerCase().includes(w))) n /= 2;
    if (n >= 0) hits.push({ i, n: n - a.length / 100 });
  }
  return hits.sort((x, y) => y.n - x.n).map(h => h.i);
}
