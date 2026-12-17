import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

import { CatalogService } from '../../core/catalog.service';
import { nextMonday, toDateOnly, toPickerDate } from '../../core/clinic-time';
import { GenerateWeekResult } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { LocalDatePipe } from '../../shared/time.pipes';
import { AdminApi } from './admin.api';

/**
 * Generates one week of slots for every active doctor at the location (BR-02, ADR-0007). Idempotent: running it
 * again only adds missing slots, so the result says how many were new.
 */
@Component({
  selector: 'app-generate-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDatepickerModule, MatDialogModule, MatFormFieldModule, MatInputModule, LocalDatePipe],
  template: `
    <h2 mat-dialog-title>Generate a week of slots</h2>
    <mat-dialog-content class="form">
      <p class="muted">Creates the slots for every active doctor at your location, Monday to Sunday. Running it again for the same week only adds what is missing.</p>
      @if (error(); as message) {
        <p class="banner bad" role="alert">{{ message }}</p>
      }
      @if (result(); as r) {
        <p class="banner ok" role="status">
          Week of {{ r.weekStart | localDate }}: {{ r.slotsCreated }} new slots for {{ r.doctors }} doctors
          @if (r.slotsCreated < r.slotsPlanned) { ({{ r.slotsPlanned - r.slotsCreated }} already existed) }.
        </p>
      }
      <mat-form-field appearance="outline">
        <mat-label>Week starting (Monday)</mat-label>
        <input matInput [matDatepicker]="picker" [formControl]="week" [matDatepickerFilter]="mondaysOnly" required />
        <mat-datepicker-toggle matIconSuffix [for]="picker" />
        <mat-datepicker #picker />
        <mat-hint>Up to 12 weeks ahead.</mat-hint>
      </mat-form-field>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" mat-dialog-close>Close</button>
      <button mat-flat-button type="button" (click)="generate()" [disabled]="busy() || week.invalid">
        {{ busy() ? 'Generating…' : 'Generate' }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `.form { display: grid; gap: 12px; max-width: 440px; } .form p { margin: 0; }`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GenerateDialogComponent {
  private readonly api = inject(AdminApi);

  protected readonly week = new FormControl<Date | null>(
    nextMonday(toPickerDate(inject(CatalogService).clinicToday())),
    Validators.required,
  );
  protected readonly busy = signal(false);
  protected readonly result = signal<GenerateWeekResult | null>(null);
  protected readonly error = signal<string | null>(null);

  static open(dialog: MatDialog): void {
    dialog.open(GenerateDialogComponent, { width: '480px' });
  }

  protected readonly mondaysOnly = (date: Date | null): boolean => date?.getDay() === 1;

  protected generate(): void {
    const week = this.week.value;
    if (week === null) {
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.result.set(null);
    this.api.generateWeek(toDateOnly(week)).subscribe({
      next: (result) => {
        this.busy.set(false);
        this.result.set(result);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(errorMessage(error));
      },
    });
  }
}
