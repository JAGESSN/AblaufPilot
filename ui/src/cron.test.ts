import { expect, test } from 'vitest';
import { readCron, writeCron } from './cron';

test('a schedule survives the way through the form', () => {
  expect(readCron('5 8 * * 1-5')).toEqual({ mode: 'time', at: '08:05', on: [1, 2, 3, 4, 5] });
  expect(writeCron('08:05', [5, 1, 3])).toBe('5 8 * * 1,3,5');
  expect(readCron(writeCron('23:59', [0, 6]))).toEqual({ mode: 'time', at: '23:59', on: [0, 6] });
  expect(writeCron('00:00', [0, 1, 2, 3, 4, 5, 6])).toBe('0 0 * * *');
});
test('days across the weekend stay chosen', () => {
  expect(readCron('0 8 * * 5-1')).toEqual({ mode: 'time', at: '08:00', on: [5, 6, 0, 1] });
  expect(writeCron('09:00', [5, 6, 0, 1])).toBe('0 9 * * 0,1,5,6');
  expect(readCron('0 8 * * 3-2')).toMatchObject({ on: [3, 4, 5, 6, 0, 1, 2] });
});
test('a day that is named twice counts once', () => expect(readCron('0 8 * * 1-5,2-3')).toMatchObject({ on: [1, 2, 3, 4, 5] }));
test('anything the form cannot show stays an expression', () => {
  expect(readCron('*/15 * * * *')).toEqual({ mode: 'every', n: 15 });
  for (const c of ['*/45 * * * *', '*/0 * * * *', '0 8 1 * *', '99 8 * * *', '0 8-10 * * *', '']) expect(readCron(c)).toEqual({ mode: 'cron' });
});
