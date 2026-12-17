import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';

import { AppConfig } from '../../core/app-config';
import { toDateOnly } from '../../core/clinic-time';
import { Appointment, AppointmentStatus, Doctor, Page } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { clock } from '../../shared/clock';
import { ConfirmDialogComponent } from '../../shared/confirm-dialog';
import { ALL_STATUSES, StatusComponent, statusLabel } from '../../shared/status';
import { ClinicDateTimePipe } from '../../shared/time.pipes';
import { toParams } from '../../core/params';
import { AdminApi } from './admin.api';

interface Filters {
  from?: string;
  to?: string;
  doctorId?: string;
  status?: AppointmentStatus | '';
  page: number;
}

/** The location's appointments, and BR-06 completion of the ones that have started. */
@Component({
  selector: 'app-admin-appointments',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
    MatSelectModule,
    MatTableModule,
    StatusComponent,
    ClinicDateTimePipe,
  ],
  templateUrl: './appointments.html',
  styles: `.sub { display: block; font: var(--mat-sys-body-small); } .right { text-align: right; }`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdminAppointmentsPage {
  private readonly config = inject(AppConfig);
  private readonly api = inject(AdminApi);
  private readonly dialog = inject(MatDialog);

  protected readonly columns = ['when', 'patient', 'doctor', 'status', 'action'];
  protected readonly statuses = ALL_STATUSES.map((value) => ({ value, label: statusLabel(value) }));
  protected readonly doctors = httpResource<Doctor[]>(() => this.config.url('/admin/doctors'));

  protected readonly filters = inject(NonNullableFormBuilder).group({
    from: null as Date | null,
    to: null as Date | null,
    doctorId: [''],
    status: new FormControl<AppointmentStatus | ''>('', { nonNullable: true }),
  });
  protected readonly query = signal<Filters>({ page: 1 });
  protected readonly list = httpResource<Page<Appointment>>(() => ({
    url: this.config.url('/admin/appointments'),
    params: toParams({ ...this.query(), pageSize: 25 }),
  }));

  private readonly now = clock();
  protected readonly completing = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);

  protected apply(): void {
    const { from, to, doctorId, status } = this.filters.getRawValue();
    this.actionError.set(null);
    this.query.set({
      from: from === null ? undefined : toDateOnly(from),
      to: to === null ? undefined : toDateOnly(to),
      doctorId,
      status,
      page: 1,
    });
  }

  protected goToPage(page: number): void {
    this.query.update((q) => ({ ...q, page }));
  }

  /** The API decides (BR-06: confirmed and started); the button only hides what it would certainly refuse. */
  protected canComplete(appointment: Appointment): boolean {
    return appointment.status === 'Confirmed' && Date.parse(appointment.startsAtUtc) <= this.now();
  }

  protected complete(appointment: Appointment): void {
    ConfirmDialogComponent.ask(this.dialog, {
      title: 'Mark as completed?',
      message: `${appointment.patientName} with ${appointment.doctorName}. This can't be undone.`,
      confirm: 'Mark completed',
      cancel: 'Go back',
    }).subscribe((confirmed) => {
      if (!confirmed) {
        return;
      }
      this.completing.set(appointment.id);
      this.actionError.set(null);
      this.api.complete(appointment.id).subscribe({
        next: () => {
          this.completing.set(null);
          this.list.reload();
        },
        error: (error: unknown) => {
          this.completing.set(null);
          this.actionError.set(errorMessage(error));
          this.list.reload();
        },
      });
    });
  }

  protected errorText(error: unknown): string {
    return errorMessage(error);
  }
}
