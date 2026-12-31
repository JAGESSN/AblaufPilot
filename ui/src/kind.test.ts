import { expect, test } from 'vitest';
import program from '../../tests/AblaufPilot.AiEval/Program.cs?raw';
import asked from '../../tests/AblaufPilot.AiEval/Questions.cs?raw';
import { isThanks, kindOf } from './kind';

// The same wishes and questions the models are measured with.
test('questions and wishes are told apart', () => {
  const wishes = [...program.matchAll(/^\s*new\("((?:[^"\\]|\\.)+)", \[/gm)].map(m => m[1]);
  const questions = [...asked.matchAll(/^\s*new\("(?:de|en)", "([^"]+)"/gm)].map(m => m[1]);
  expect(wishes.length).toBeGreaterThan(40); expect(questions.length).toBeGreaterThan(50);
  expect(wishes.filter(w => kindOf(w) !== 'build')).toEqual([]);
  // Without a question mark this could be either, a click corrects it.
  expect(questions.filter(q => kindOf(q) !== 'ask')).toEqual(['Excel says my file is locked']);
});
test('polite wishes are still wishes', () => {
  expect(kindOf('Kannst du alle PDFs umbenennen?')).toBe('build');
  expect(kindOf('Could you please copy the file?')).toBe('build');
  expect(kindOf('Zeig mir eine Meldung mit Hallo')).toBe('build');
  expect(kindOf('Zeig mir, wie ich einen Auslöser anlege')).toBe('ask');
  expect(kindOf('Und in Englisch?')).toBe('ask');
});
test('conditions and "how many" are work, a polite question stays a question', () => {
  for (const w of ['Do not copy hidden files', 'Do step 4 before step 2', 'When the file does not exist, show a message', 'Show me how many files there were at the end', 'Ist die Datei größer als 1 MB, überspring sie', 'Zeig mir, wie viele Dateien es waren', 'Sag mir Bescheid, wenn der Flow fertig ist']) expect(kindOf(w), w).toBe('build');
  for (const q of ['Kannst du mir erklären, was eine Variable ist?', 'Can you tell me how to create a schedule?', 'Wie stoppe ich einen Flow? Wenn ich Esc drücke, passiert nichts.']) expect(kindOf(q), q).toBe('ask');
});
test('thanks are no wish for a flow', () => {
  for (const x of ['Danke, das passt so', 'danke', 'Super, vielen Dank!', 'ok, passt', 'Perfekt. Danke dir', 'Thanks, that works', 'Great, thank you very much!', 'Ja, das ist gut so']) { expect(isThanks(x), x).toBe(true); expect(kindOf(x), x).toBe('ask'); }
  for (const x of ['Danke, jetzt noch eine Meldung am Ende', 'ja', 'ok', 'Super, und jetzt lösche die Kopie', 'Thanks, now add a message', 'Gut sortieren', 'Sag Danke']) expect(isThanks(x), x).toBe(false);
  expect(kindOf('Danke, jetzt noch eine Meldung am Ende')).toBe('build');
});
