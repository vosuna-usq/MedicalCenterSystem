import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { Observable } from 'rxjs';

import { CatalogService } from '../../core/catalog.service';
import { DayOfWeek, Doctor, DoctorInput, Shift } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { AdminApi } from './admin.api';

/** The clinic opens Monday to Saturday; Sunday is the separate emergencies flag (BR-01). */
export const CLINIC_DAYS: readonly DayOfWeek[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

export const SHIFTS: readonly { value: Shift; label: string }[] = [
  { value: 'Morning', label: 'Morning, 8:00 to 13:00' },
  { value: 'Afternoon', label: 'Afternoon, 13:00 to 19:00' },
];

/** Registers a specialist at the administrator's location, or edits one. Resolves with the saved doctor. */
@Component({
  selector: 'app-doctor-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatSlideToggleModule,
  ],
  template: `
    <h2 mat-dialog-title>{{ doctor ? 'Edit doctor' : 'Add a doctor' }}</h2>
    <form [formGroup]="form" (ngSubmit)="save()">
      <mat-dialog-content class="form">
        @if (error(); as message) {
          <p class="banner bad" role="alert">{{ message }}</p>
        }
        <div class="row">
          <mat-form-field appearance="outline">
            <mat-label>First name</mat-label>
            <input matInput formControlName="firstName" required maxlength="80" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Last name</mat-label>
            <input matInput formControlName="lastName" required maxlength="80" />
          </mat-form-field>
        </div>
        <mat-form-field appearance="outline">
          <mat-label>Specialty</mat-label>
          <mat-select formControlName="specialtyId" required>
            @for (specialty of catalog.specialtyList(); track specialty.id) {
              <mat-option [value]="specialty.id">{{ specialty.name }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>Shift</mat-label>
          <mat-select formControlName="shift" required>
            @for (shift of shifts; track shift.value) {
              <mat-option [value]="shift.value">{{ shift.label }}</mat-option>
            }
          </mat-select>
          @if (doctor) {
            <mat-hint>Shift and days can't change while upcoming weeks are generated.</mat-hint>
          }
        </mat-form-field>
        <fieldset>
          <legend>Working days</legend>
          @for (day of days; track day) {
            <mat-checkbox [checked]="workingDays().has(day)" (change)="toggleDay(day, $event.checked)">{{ day }}</mat-checkbox>
          }
          @if (workingDays().size === 0) {
            <p class="hint-error">Pick at least one day.</p>
          }
        </fieldset>
        <mat-slide-toggle formControlName="coversSundayEmergencies">Covers Sunday emergencies</mat-slide-toggle>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>Cancel</button>
        <button mat-flat-button type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : 'Save' }}</button>
      </mat-dialog-actions>
    </form>
  `,
  styles: `
    .form { display: grid; gap: 4px; min-width: min(480px, 80vw); }
    .row { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    fieldset { border: 1px solid var(--mat-sys-outline-variant); border-radius: var(--app-radius); margin: 0 0 12px; padding: 8px 12px; }
    legend { font: var(--mat-sys-body-small); color: var(--app-muted); padding: 0 4px; }
    .hint-error { color: var(--app-bad); font: var(--mat-sys-body-small); margin: 4px 0 0; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DoctorDialogComponent {
  private readonly api = inject(AdminApi);
  private readonly ref = inject<MatDialogRef<DoctorDialogComponent, Doctor>>(MatDialogRef);
  protected readonly catalog = inject(CatalogService);
  protected readonly doctor = inject<Doctor | null>(MAT_DIALOG_DATA);
  protected readonly days = CLINIC_DAYS;
  protected readonly shifts = SHIFTS;

  protected readonly form = inject(NonNullableFormBuilder).group({
    firstName: [this.doctor?.firstName ?? '', [Validators.required, Validators.maxLength(80)]],
    lastName: [this.doctor?.lastName ?? '', [Validators.required, Validators.maxLength(80)]],
    specialtyId: [this.doctor?.specialtyId ?? '', Validators.required],
    shift: [this.doctor?.shift ?? ('Morning' as Shift), Validators.required],
    coversSundayEmergencies: [this.doctor?.coversSundayEmergencies ?? false],
  });
  protected readonly workingDays = signal(new Set<DayOfWeek>(this.doctor?.workingDays ?? CLINIC_DAYS.slice(0, 5)));
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  static open(dialog: MatDialog, doctor: Doctor | null): Observable<Doctor | undefined> {
    return dialog
      .open<DoctorDialogComponent, Doctor | null, Doctor>(DoctorDialogComponent, { data: doctor, autoFocus: 'first-tabbable' })
      .afterClosed();
  }

  protected toggleDay(day: DayOfWeek, checked: boolean): void {
    this.workingDays.update((current) => {
      const next = new Set(current);
      if (checked) {
        next.add(day);
      } else {
        next.delete(day);
      }
      return next;
    });
  }

  protected save(): void {
    if (this.form.invalid || this.workingDays().size === 0) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    const input: DoctorInput = {
      ...value,
      firstName: value.firstName.trim(),
      lastName: value.lastName.trim(),
      workingDays: CLINIC_DAYS.filter((d) => this.workingDays().has(d)),
    };
    this.saving.set(true);
    this.error.set(null);
    const request = this.doctor ? this.api.updateDoctor(this.doctor.id, input) : this.api.createDoctor(input);
    request.subscribe({
      next: (saved) => {
        this.ref.close(saved);
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.error.set(errorMessage(error));
      },
    });
  }
}
