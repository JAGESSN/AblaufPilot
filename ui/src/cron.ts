/** Sunday is 0 for cron, but the week starts on Monday. */
export const WEEK = [1, 2, 3, 4, 5, 6, 0];

/** Intervals that fit into an hour without a remainder. */
export const EVERY = [1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30];

export function readCron(c: string): { mode: 'time'; at: string; on: number[] } | { mode: 'every'; n: number } | { mode: 'cron' } {
  const every = /^\*\/(\d+) \* \* \* \*$/.exec(c), m = /^(\d{1,2}) (\d{1,2}) \* \* (\*|[0-6](?:[-,][0-6])*)$/.exec(c);
  // Cron starts anew every hour: */45 would run at 0 and 45, which is no interval of 45 minutes.
  if (every && EVERY.includes(+every[1])) return { mode: 'every', n: +every[1] };
  if (!m || +m[1] > 59 || +m[2] > 23) return { mode: 'cron' };
  // A range may go across the weekend, 5-1 is Friday to Monday. A day can be named twice.
  const on = m[3] === '*' ? WEEK : [...new Set(m[3].split(',').flatMap(x => { const [a, b = a] = x.split('-').map(Number); return Array.from({ length: (b - a + 7) % 7 + 1 }, (_, i) => (a + i) % 7); }))];
  return { mode: 'time', at: m[2].padStart(2, '0') + ':' + m[1].padStart(2, '0'), on };
}
export const writeCron = (at: string, on: number[]) => { const [h, m] = at.split(':').map(Number); return m + ' ' + h + ' * * ' + (on.length === 7 || !on.length ? '*' : [...on].sort().join(',')); };
