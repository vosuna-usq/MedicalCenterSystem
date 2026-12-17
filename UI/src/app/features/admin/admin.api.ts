import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { AppConfig } from '../../core/app-config';
import { Appointment, DayOffResult, Doctor, DoctorInput, GenerateWeekResult } from '../../core/models';

/** The administrator's writes, all scoped by the API to the administrator's location (ADR-0002). */
@Injectable({ providedIn: 'root' })
export class AdminApi {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfig);

  createDoctor(input: DoctorInput): Observable<Doctor> {
    return this.http.post<Doctor>(this.config.url('/admin/doctors'), input);
  }

  updateDoctor(id: string, input: DoctorInput): Observable<Doctor> {
    return this.http.put<Doctor>(this.config.url(`/admin/doctors/${encodeURIComponent(id)}`), input);
  }

  markDayOff(doctorId: string, date: string, reason: string | null): Observable<DayOffResult> {
    return this.http.post<DayOffResult>(this.config.url(`/admin/doctors/${encodeURIComponent(doctorId)}/days-off`), {
      date,
      reason,
    });
  }

  generateWeek(weekStart: string): Observable<GenerateWeekResult> {
    return this.http.post<GenerateWeekResult>(this.config.url('/admin/schedule/generate'), { weekStart });
  }

  complete(appointmentId: string): Observable<Appointment> {
    return this.http.post<Appointment>(
      this.config.url(`/admin/appointments/${encodeURIComponent(appointmentId)}/complete`),
      null,
    );
  }
}
