/** Sunday is 0 for cron, but the week starts on Monday. */
export const WEEK = [1, 2, 3, 4, 5, 6, 0];

export function readCron(c: string): { mode: 'time'; at: string; on: number[] } | { mode: 'every'; n: number } | { mode: 'cron' } {
  const every = /^\*\/(\d+) \* \* \* \*$/.exec(c), m = /^(\d{1,2}) (\d{1,2}) \* \* (\*|[0-6](?:[-,][0-6])*)$/.exec(c);
  if (every) return { mode: 'every', n: +every[1] };
  if (!m || +m[1] > 59 || +m[2] > 23) return { mode: 'cron' };
  const on = m[3] === '*' ? WEEK : m[3].split(',').flatMap(x => { const [a, b = a] = x.split('-').map(Number); return Array.from({ length: Math.max(0, b - a + 1) }, (_, i) => a + i); });
  return { mode: 'time', at: m[2].padStart(2, '0') + ':' + m[1].padStart(2, '0'), on };
}
export const writeCron = (at: string, on: number[]) => { const [h, m] = at.split(':').map(Number); return m + ' ' + h + ' * * ' + (on.length === 7 || !on.length ? '*' : [...on].sort().join(',')); };
