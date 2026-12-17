// Times are shown in the clinic's time zone, never the browser's (ADR-0007): a patient in Tijuana booking at a
// Mexico City clinic sees the time on the clinic's wall clock, labelled with its zone.

const formatters = new Map<string, Intl.DateTimeFormat>();

function formatter(timeZone: string, options: Intl.DateTimeFormatOptions): Intl.DateTimeFormat {
  const key = timeZone + JSON.stringify(options);
  let cached = formatters.get(key);
  if (cached === undefined) {
    cached = new Intl.DateTimeFormat('en-US', { ...options, timeZone });
    formatters.set(key, cached);
  }
  return cached;
}

/** "Mon, Dec 21, 9:30 AM CST": an instant on the clinic's clock, with its zone. */
export function clinicDateTime(instant: string, timeZone: string): string {
  return formatter(timeZone, {
    weekday: 'short',
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
    timeZoneName: 'short',
  }).format(new Date(instant));
}

/** "9:30 AM": the clinic-local time of day, for views that already state the zone. */
export function clinicTime(instant: string, timeZone: string): string {
  return formatter(timeZone, { hour: 'numeric', minute: '2-digit' }).format(new Date(instant));
}

/** "Mon, Dec 21, 2026" for a clinic-local date (`yyyy-MM-dd`), which has no zone to convert. */
export function formatDate(date: string, style: 'short' | 'long' = 'short'): string {
  const options: Intl.DateTimeFormatOptions =
    style === 'long'
      ? { weekday: 'long', month: 'long', day: 'numeric' }
      : { weekday: 'short', month: 'short', day: 'numeric', year: 'numeric' };
  return formatter('UTC', options).format(parseDate(date));
}

/** Today's date on the clinic's clock as `yyyy-MM-dd`; the browser's own date can already be tomorrow. */
export function todayIn(timeZone: string, now: Date = new Date()): string {
  const parts = formatter(timeZone, { year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(now);
  const part = (type: Intl.DateTimeFormatPartTypes): string => parts.find((p) => p.type === type)?.value ?? '';
  return `${part('year')}-${part('month')}-${part('day')}`;
}

/** A `yyyy-MM-dd` date as a browser-local Date at midnight, for the date pickers. */
export function toPickerDate(date: string): Date {
  const utc = parseDate(date);
  return new Date(utc.getUTCFullYear(), utc.getUTCMonth(), utc.getUTCDate());
}

/** `yyyy-MM-dd` plus a number of days, without time zones getting involved. */
export function addDays(date: string, days: number): string {
  const result = parseDate(date);
  result.setUTCDate(result.getUTCDate() + days);
  return result.toISOString().slice(0, 10);
}

/** A date picked in the browser (local midnight) as `yyyy-MM-dd`, using the date the user saw. */
export function toDateOnly(value: Date): string {
  const month = String(value.getMonth() + 1).padStart(2, '0');
  const day = String(value.getDate()).padStart(2, '0');
  return `${value.getFullYear()}-${month}-${day}`;
}

/** The first Monday after `from` (a browser-local date), the default for the week pickers. */
export function nextMonday(from: Date): Date {
  const result = new Date(from.getFullYear(), from.getMonth(), from.getDate());
  result.setDate(result.getDate() + ((8 - result.getDay()) % 7 || 7));
  return result;
}

function parseDate(date: string): Date {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date);
  if (match === null) {
    throw new Error(`Not a yyyy-MM-dd date: ${date}`);
  }
  return new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])));
}
