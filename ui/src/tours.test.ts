import { expect, test } from 'vitest';
import { TOURS, tourFor } from './tours';

const code = Object.values(import.meta.glob<string>('./*.tsx', { eager: true, query: '?raw', import: 'default' })).join('\n');
const fixed = new Set([...code.matchAll(/(?:tour="|tour: '|\], ')([\w-]+)["']/g)].map(m => m[1])), made = [...code.matchAll(/tour=\{'([a-z]+-)' \+/g)].map(m => m[1]);

test('every stop points at a real control', () => {
  const lost = TOURS.flatMap(t => t.stops.map(s => s.at)).filter(a => !fixed.has(a) && !made.some(p => a.startsWith(p)));
  expect(lost).toEqual([]);
});
test('a tour leads back only to its own earlier stops, and says what to do', () => {
  for (const t of TOURS) t.stops.forEach((s, i) => {
    if (s.back) expect(t.stops.slice(0, i).some(x => x.at === s.back), t.id + ' ' + s.at).toBe(true);
    for (const w of [...s.de, ...s.en]) expect(w.length).toBeGreaterThan(3);
    expect(s.de[1].length + s.en[1].length, t.id + ' ' + s.at).toBeLessThan(330);
  });
  expect(new Set(TOURS.map(t => t.id)).size).toBe(TOURS.length);
});
test('a question is offered the tour that shows it', () => {
  const id = (q: string, chapter = '', slug = '') => tourFor(q, chapter ? [{ chapter, slug }] : [])?.id;
  expect(id('Wie baue ich meinen ersten Flow?')).toBe('first');
  expect(id('Zeig mir, wie ich aufzeichne')).toBe('record');
  expect(id('Wie nehme ich auf, was ich tue?')).toBe('record');
  expect(id('Wie zeichne ich in SAP etwas auf?')).toBe('sap');
  expect(id('Wie lege ich einen Zeitplan für meinen SAP-Flow an?')).toBe('schedule');
  expect(id('How do I pick a UI element?')).toBe('element');
  expect(id('Wie suche ich einen Fehler?')).toBe('errors');
  expect(id('Wie lege ich einen Zeitplan an?')).toBe('schedule');
  expect(id('Where do I store passwords?')).toBe('secrets');
  expect(id('Wie schalte ich den Assistenten ein? Assistent einschalten')).toBe('assistant');
  expect(id('How do I connect Claude Code?')).toBe('agent');
  expect(id('Wie drucke ich das Handbuch?')).toBe('print');
  expect(id('Kann er jeden Morgen starten?', '08-ausloeser', 'zeitplan')).toBe('schedule');
  // Facts are not demonstrations, and nothing is offered that does not fit.
  expect(id('Werden Kennwörter aufgezeichnet?', '04-ui-elemente', 'klicken-ohne-maus')).toBeUndefined();
  expect(id('Wie wird das Wetter?')).toBeUndefined();
});
