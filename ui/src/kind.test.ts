import { expect, test } from 'vitest';
import program from '../../tests/AblaufPilot.AiEval/Program.cs?raw';
import asked from '../../tests/AblaufPilot.AiEval/Questions.cs?raw';
import { kindOf } from './kind';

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
