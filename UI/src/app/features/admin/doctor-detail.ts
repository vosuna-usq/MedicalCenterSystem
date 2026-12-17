import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';

import { AppConfig } from '../../core/app-config';
import { CatalogService } from '../../core/catalog.service';
import { toDateOnly, toPickerDate } from '../../core/clinic-time';
import { DayOff, DayOffResult, Doctor, WeekSchedule } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { toParams } from '../../core/params';
import { ConfirmDialogComponent } from '../../shared/confirm-dialog';
import { ClinicTimePipe, LocalDatePipe } from '../../shared/time.pipes';
import { WeekNavComponent } from '../../shared/week-nav';
import { AdminApi } from './admin.api';
import { DoctorDialogComponent } from './doctor-dialog';

/** One doctor's week of slots and days off (BR-05). Other locations' doctors answer 404 (ADR-0002). */
@Component({
  selector: 'app-doctor-detail',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
    RouterLink,
    ClinicTimePipe,
    LocalDatePipe,
    WeekNavComponent,
  ],
  templateUrl: './doctor-detail.html',
  styleUrls: ['../../shared/week.scss', './doctor-detail.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DoctorDetailPage {
  private readonly config = inject(AppConfig);
  private readonly api = inject(AdminApi);
  private readonly dialog = inject(MatDialog);
  protected readonly catalog = inject(CatalogService);

  /** Route parameter. */
  readonly id = input.required<string>();

  private readonly base = computed(() => `/admin/doctors/${encodeURIComponent(this.id())}` as const);
  protected readonly doctor = httpResource<Doctor>(() => this.config.url(this.base()));
  protected readonly weekStart = signal<string | null>(null);
  protected readonly schedule = httpResource<WeekSchedule>(() => ({
    url: this.config.url(`${this.base()}/schedule`),
    params: toParams({ weekStart: this.weekStart() }),
  }));
  protected readonly week = computed(() => (this.schedule.hasValue() ? this.schedule.value() : null));
  protected readonly daysOff = httpResource<DayOff[]>(() => this.config.url(`${this.base()}/days-off`));
  protected readonly upcomingDaysOff = computed(() => {
    const today = this.catalog.clinicToday();
    return (this.daysOff.hasValue() ? this.daysOff.value() : []).filter((d) => d.date >= today).sort((a, b) => a.date.localeCompare(b.date));
  });

  protected readonly dayOffForm = inject(NonNullableFormBuilder).group({
    date: new FormControl<Date | null>(null, Validators.required),
    reason: ['', Validators.maxLength(250)],
  });
  protected readonly today = computed(() => toPickerDate(this.catalog.clinicToday()));
  protected readonly saving = signal(false);
  protected readonly dayOffResult = signal<DayOffResult | null>(null);
  protected readonly dayOffError = signal<string | null>(null);

  protected edit(doctor: Doctor): void {
    DoctorDialogComponent.open(this.dialog, doctor).subscribe((saved) => {
      if (saved !== undefined) {
        this.doctor.set(saved);
      }
    });
  }

  protected markDayOff(doctor: Doctor): void {
    const { date, reason } = this.dayOffForm.getRawValue();
    if (date === null || this.dayOffForm.invalid) {
      this.dayOffForm.markAllAsTouched();
      return;
    }
    const day = toDateOnly(date);
    ConfirmDialogComponent.ask(this.dialog, {
      title: 'Mark a day off?',
      message: `${doctor.firstName} ${doctor.lastName} will be unavailable on ${day}. That day's slots close and any booked appointments are cancelled by the clinic. A day off can't be removed yet.`,
      confirm: 'Mark day off',
      cancel: 'Go back',
    }).subscribe((confirmed) => {
      if (!confirmed) {
        return;
      }
      this.saving.set(true);
      this.dayOffError.set(null);
      this.dayOffResult.set(null);
      this.api.markDayOff(doctor.id, day, reason.trim() === '' ? null : reason.trim()).subscribe({
        next: (result) => {
          this.saving.set(false);
          this.dayOffResult.set(result);
          this.dayOffForm.reset();
          this.daysOff.reload();
          this.schedule.reload();
        },
        error: (error: unknown) => {
          this.saving.set(false);
          this.dayOffError.set(errorMessage(error));
        },
      });
    });
  }

  protected errorText(error: unknown): string {
    return errorMessage(error);
  }
}
