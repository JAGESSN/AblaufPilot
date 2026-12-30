import { expect, test } from 'vitest';
import { blocks, plainText } from './markdown';

test('the blocks of the manual are recognised', () => {
  const b = blocks('Ein\nAbsatz\n\n- a\n  weiter\n- b\n\n1. x\n2. y\n\n| T | W |\n| --- | --- |\n| `F1` | Hilfe |\n\n> **Achtung:** so\n\n```\n- kein Punkt\n```\n![Bild](../../bilder/a.png)');
  expect(b.map(x => x.k)).toEqual(['p', 'ul', 'ol', 'table', 'note', 'code', 'img']);
  expect(b[0]).toEqual({ k: 'p', text: 'Ein Absatz' });
  expect(b[1]).toEqual({ k: 'ul', items: ['a weiter', 'b'] });
  expect(b[3]).toEqual({ k: 'table', head: ['T', 'W'], rows: [['`F1`', 'Hilfe']] });
  expect(b[5]).toEqual({ k: 'code', text: '- kein Punkt' });
});
test('plain text keeps the words only', () => expect(plainText('Sieh **hier** [nach](x.md#y): `F1`')).toBe('Sieh hier nach : F1'.replace(' :', ':')));
