import { HttpErrorResponse } from '@angular/common/http';

import { Problem } from './models';

/**
 * Messages for the API's error codes where the wording for a patient or a receptionist should differ from the
 * API's title. Any other code shows the API's title, which is already written for people.
 */
const MESSAGES: Readonly<Record<string, string>> = {
  'appointment.insurance_not_eligible':
    'Your insurer reports that you are not covered for this appointment. The slot was released; please contact your insurer.',
  'appointment.already_started': 'This appointment has already started, so it can no longer be cancelled.',
  'appointment.hold_expired': 'The reservation expired before your insurer answered, and the slot was released.',
  'appointment.not_started': 'An appointment can only be completed once it has started.',
  'appointment.slot_taken': 'Someone booked this slot a moment ago. Please pick another time.',
  'slot.not_bookable': 'The doctor is no longer available at this time. Please pick another slot.',
  'slot.in_past': 'This slot has already started. Please pick a later one.',
  'doctor.schedule_has_future_slots':
    'This doctor already has slots generated for upcoming weeks, so the shift and working days cannot change yet. Other details can.',
  concurrency_conflict: 'Someone else changed this at the same time. Reload and try again.',
};

/** The ProblemDetails body of an API error, if it has one. */
export function problemOf(error: unknown): Problem | null {
  if (error instanceof HttpErrorResponse && typeof error.error === 'object' && error.error !== null) {
    return error.error as Problem;
  }
  return null;
}

export function problemCode(error: unknown): string | null {
  return problemOf(error)?.code ?? null;
}

/** A message a person can act on, for any error an API call can end with. */
export function errorMessage(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) {
    return 'Something went wrong. Please try again.';
  }
  if (error.status === 0) {
    return 'The server could not be reached. Check your connection and try again.';
  }

  const problem = problemOf(error);
  const mapped = problem?.code === undefined ? undefined : MESSAGES[problem.code];
  if (mapped !== undefined) {
    return mapped;
  }

  switch (error.status) {
    case 400: {
      const first = Object.values(problem?.errors ?? {})[0]?.[0];
      return first ?? problem?.title ?? 'Some of the details are not valid.';
    }
    case 401:
      return 'Your session has ended. Please sign in again.';
    case 403:
      return 'You do not have access to this.';
    case 404:
      return 'This could not be found. It may belong to another patient or location.';
    case 409:
      return problem?.title ?? 'Someone else changed this at the same time. Reload and try again.';
    case 422:
      return problem?.title ?? 'This request could not be completed.';
    case 429:
      return 'Too many attempts. Wait a minute and try again.';
    default:
      return 'Something went wrong on our side. Please try again in a moment.';
  }
}
