import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';

import { AppConfig } from '../../core/app-config';
import { CatalogService } from '../../core/catalog.service';
import { toDateOnly } from '../../core/clinic-time';
import { AvailableSlot, Page } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { ClinicDateTimePipe } from '../../shared/time.pipes';
import { toParams } from '../../core/params';
import { PatientApi, SlotQuery } from './patient.api';

/** BR-03 search at any location, then booking with the three answers of ADR-0004. */
@Component({
  selector: 'app-search',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
    MatSelectModule,
    MatTableModule,
    ClinicDateTimePipe,
  ],
  templateUrl: './search.html',
  styles: `
    .doctor-filter { flex-basis: 100%; margin: 4px 0 0; display: flex; align-items: center; gap: 8px; }
    .link { padding: 0 4px; min-width: 0; margin-left: -4px; }
    td .muted { display: block; font: var(--mat-sys-body-small); }
    .right { text-align: right; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SearchPage {
  private readonly config = inject(AppConfig);
  private readonly api = inject(PatientApi);
  private readonly router = inject(Router);
  protected readonly catalog = inject(CatalogService);

  protected readonly columns = ['when', 'doctor', 'location', 'book'];
  protected readonly filters = inject(NonNullableFormBuilder).group({
    locationId: [''],
    specialtyId: [''],
    from: null as Date | null,
    to: null as Date | null,
  });

  /** The doctor picked from a result row ("only this doctor"), with the name to show. */
  protected readonly doctor = signal<{ id: string; name: string } | null>(null);
  protected readonly query = signal<SlotQuery>({ page: 1 });
  protected readonly results = httpResource<Page<AvailableSlot>>(() => ({
    url: this.config.url('/slots'),
    params: toParams(this.query()),
  }));

  protected readonly booking = signal<string | null>(null);
  protected readonly outcome = signal<string | null>(null);

  protected search(): void {
    const { locationId, specialtyId, from, to } = this.filters.getRawValue();
    this.outcome.set(null);
    this.query.set({
      locationId,
      specialtyId,
      doctorId: this.doctor()?.id,
      from: from === null ? undefined : toDateOnly(from),
      to: to === null ? undefined : toDateOnly(to),
      page: 1,
    });
  }

  protected onlyDoctor(slot: AvailableSlot | null): void {
    this.doctor.set(slot === null ? null : { id: slot.doctorId, name: slot.doctorName });
    this.search();
  }

  protected clear(): void {
    this.filters.reset();
    this.doctor.set(null);
    this.search();
  }

  protected goToPage(page: number): void {
    this.query.update((q) => ({ ...q, page }));
  }

  protected errorText(error: unknown): string {
    return errorMessage(error);
  }

  protected book(slot: AvailableSlot): void {
    this.booking.set(slot.slotId);
    this.outcome.set(null);
    this.api.book(slot.slotId).subscribe({
      // 201 confirmed or 202 pending: the appointment page shows which, and follows a pending one.
      next: (response) => {
        this.booking.set(null);
        if (response.body !== null) {
          void this.router.navigate(['/patient/appointments', response.body.id], {
            queryParams: { booked: response.status === 201 ? 'confirmed' : 'pending' },
          });
        }
      },
      error: (error: unknown) => {
        this.booking.set(null);
        this.outcome.set(errorMessage(error));
        this.results.reload();
      },
    });
  }
}
