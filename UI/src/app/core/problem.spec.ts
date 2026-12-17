import { HttpErrorResponse } from '@angular/common/http';

import { errorMessage, problemCode } from './problem';

function apiError(status: number, body: object | null): HttpErrorResponse {
  return new HttpErrorResponse({ status, error: body });
}

describe('errorMessage', () => {
  it('maps a known code to its own wording', () => {
    const error = apiError(422, { title: 'Insurance not eligible.', code: 'appointment.insurance_not_eligible' });
    expect(errorMessage(error)).toContain('not covered');
    expect(problemCode(error)).toBe('appointment.insurance_not_eligible');
  });

  it('says a slot was taken on the booking 409', () => {
    expect(errorMessage(apiError(409, { code: 'appointment.slot_taken' }))).toContain('Someone booked this slot');
  });

  it("falls back to the API's title for other codes", () => {
    expect(errorMessage(apiError(422, { title: 'A schedule week starts on a Monday.', code: 'schedule.week_start_not_monday' }))).toBe(
      'A schedule week starts on a Monday.',
    );
  });

  it('shows the first validation error of a 400', () => {
    expect(errorMessage(apiError(400, { title: 'One or more validation errors occurred.', errors: { Email: ['The Email field is required.'] } }))).toBe(
      'The Email field is required.',
    );
  });

  it('explains a network failure, a rate limit and a server error', () => {
    expect(errorMessage(apiError(0, null))).toContain('could not be reached');
    expect(errorMessage(apiError(429, null))).toContain('Too many attempts');
    expect(errorMessage(apiError(500, null))).toContain('on our side');
    expect(errorMessage(new Error('boom'))).toContain('Something went wrong');
  });
});
