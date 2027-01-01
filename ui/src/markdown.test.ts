import { expect, test } from 'vitest';
import { blocks, keys, plainText } from './markdown';

test('the blocks of the manual are recognised', () => {
  const b = blocks('Ein\nAbsatz\n\n- a\n  weiter\n- b\n\n1. x\n2. y\n\n| T | W |\n| --- | --- |\n| `F1` | Hilfe |\n\n> **Achtung:** so\n\n```\n- kein Punkt\n```\n![Bild](../../bilder/a.png)');
  expect(b.map(x => x.k)).toEqual(['p', 'ul', 'ol', 'table', 'note', 'code', 'img']);
  expect(b[0]).toEqual({ k: 'p', text: 'Ein Absatz' });
  expect(b[1]).toEqual({ k: 'ul', items: ['a weiter', 'b'] });
  expect(b[3]).toEqual({ k: 'table', head: ['T', 'W'], rows: [['`F1`', 'Hilfe']] });
  expect(b[5]).toEqual({ k: 'code', text: '- kein Punkt' });
});
test('a note says what kind it is', () => {
  expect(blocks('> [!TIP]\n> Kurz\n> gesagt\n\n> Ohne Art')).toEqual([{ k: 'note', kind: 'tip', text: 'Kurz gesagt' }, { k: 'note', kind: 'note', text: 'Ohne Art' }]);
  expect(plainText('> [!WARNING]\n> Vorher sichern')).toBe('Vorher sichern');
});
test('only keys look like keys', () => {
  expect(keys('Strg+Umschalt+F12')).toEqual(['Strg', 'Umschalt', 'F12']);
  for (const k of ['F1', 'Esc', 'Alt+Pfeil hoch', 'Ctrl+Z', 'Alt+Left', 'Strg']) expect(keys(k), k).toBeTruthy();
  for (const k of ['A', '100', 'Betrag', 'E', '%Files%', 'var.set', 'TRUE']) expect(keys(k), k).toBeNull();
});
test('plain text keeps the words only', () => expect(plainText('Sieh **hier** [nach](x.md#y): `F1`')).toBe('Sieh hier nach : F1'.replace(' :', ':')));
