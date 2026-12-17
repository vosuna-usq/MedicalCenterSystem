import { addDays, clinicDateTime, clinicTime, formatDate, nextMonday, toDateOnly, toPickerDate, todayIn } from './clinic-time';

describe('clinic time (ADR-0007)', () => {
  // 15:00 UTC on Monday 21 December 2026.
  const instant = '2026-12-21T15:00:00Z';

  it("shows an instant on the clinic's clock, whatever the browser's zone", () => {
    expect(clinicTime(instant, 'America/Mexico_City')).toBe('9:00 AM');
    expect(clinicTime(instant, 'America/Tijuana')).toBe('7:00 AM');
  });

  it('accepts the offset form the API sends', () => {
    expect(clinicTime('2026-12-21T09:00:00-06:00', 'America/Mexico_City')).toBe('9:00 AM');
  });

  it('labels the zone in the full form', () => {
    expect(clinicDateTime(instant, 'America/Tijuana')).toMatch(/^Mon, Dec 21, 7:00 AM PST$/);
  });

  it('formats a clinic-local date without shifting it a day', () => {
    expect(formatDate('2026-12-21')).toBe('Mon, Dec 21, 2026');
    expect(formatDate('2026-12-21', 'long')).toBe('Monday, December 21');
  });

  it('adds days across a month and a year', () => {
    expect(addDays('2026-12-28', 7)).toBe('2027-01-04');
    expect(addDays('2027-01-04', -7)).toBe('2026-12-28');
  });

  it('turns a picked date into yyyy-MM-dd as the user saw it', () => {
    expect(toDateOnly(new Date(2026, 11, 21))).toBe('2026-12-21');
  });

  it("takes today's date from the clinic's clock", () => {
    // 03:00 UTC on 17 December is still the evening of the 16th in Mexico City.
    const now = new Date('2026-12-17T03:00:00Z');
    expect(todayIn('America/Mexico_City', now)).toBe('2026-12-16');
    expect(todayIn('UTC', now)).toBe('2026-12-17');
  });

  it('turns yyyy-MM-dd into a picker date and back', () => {
    expect(toDateOnly(toPickerDate('2026-12-21'))).toBe('2026-12-21');
  });

  it('finds the next Monday', () => {
    expect(toDateOnly(nextMonday(new Date(2026, 11, 16)))).toBe('2026-12-21'); // Wednesday
    expect(toDateOnly(nextMonday(new Date(2026, 11, 21)))).toBe('2026-12-28'); // Monday: the following one
    expect(toDateOnly(nextMonday(new Date(2026, 11, 20)))).toBe('2026-12-21'); // Sunday
  });
});
