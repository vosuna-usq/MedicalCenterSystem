import { HttpClient, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { AppConfig } from '../../core/app-config';
import { Appointment } from '../../core/models';

export interface SlotQuery {
  locationId?: string;
  specialtyId?: string;
  doctorId?: string;
  from?: string;
  to?: string;
  page: number;
}

/** The patient's writes. Reads use httpResource in the components. */
@Injectable({ providedIn: 'root' })
export class PatientApi {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfig);

  /**
   * Books a slot (ADR-0004). Resolves with the full response: 201 means confirmed, 202 means the insurer didn't
   * answer in time and the hold is pending. 422 (not covered) and 409 (taken) arrive as errors.
   */
  book(slotId: string): Observable<HttpResponse<Appointment>> {
    return this.http.post<Appointment>(this.config.url('/appointments'), { slotId }, { observe: 'response' });
  }

  cancel(appointmentId: string): Observable<Appointment> {
    return this.http.post<Appointment>(this.config.url(`/appointments/${encodeURIComponent(appointmentId)}/cancel`), null);
  }
}
