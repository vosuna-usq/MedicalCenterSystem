import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';

import { AppConfig } from '../../core/app-config';
import { CatalogService } from '../../core/catalog.service';
import { DayOfWeek, Doctor } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { DoctorDialogComponent } from './doctor-dialog';
import { GenerateDialogComponent } from './generate-dialog';

/** The location's specialists (BR-01). The API only returns the administrator's own location's doctors. */
@Component({
  selector: 'app-doctors',
  imports: [MatButtonModule, MatProgressBarModule, MatTableModule, RouterLink],
  template: `
    <div class="page">
      <header class="page-header">
        <div>
          <h1>Doctors</h1>
          <p>Specialists at {{ catalog.myLocation()?.name ?? 'your location' }}. Open one to see their week and days off.</p>
        </div>
        <div class="actions">
          <button mat-stroked-button type="button" (click)="generate()">Generate a week</button>
          <button mat-flat-button type="button" (click)="edit(null)">Add a doctor</button>
        </div>
      </header>

      <section class="panel" aria-label="Doctors">
        @if (doctors.isLoading()) {
          <mat-progress-bar mode="indeterminate" aria-label="Loading doctors" />
        }
        @if (doctors.error(); as error) {
          <p class="banner bad" role="alert">{{ errorText(error) }}</p>
        } @else if (doctors.value(); as list) {
          @if (list.length === 0) {
            <div class="empty"><strong>No doctors yet.</strong>Add the first specialist for this location.</div>
          } @else {
            <div class="table-wrap">
              <table mat-table [dataSource]="list">
                <ng-container matColumnDef="name">
                  <th mat-header-cell *matHeaderCellDef>Doctor</th>
                  <td mat-cell *matCellDef="let d">
                    <a [routerLink]="['/admin/doctors', d.id]">{{ d.lastName }}, {{ d.firstName }}</a>
                    @if (!d.isActive) { <span class="muted"> (inactive)</span> }
                  </td>
                </ng-container>
                <ng-container matColumnDef="specialty">
                  <th mat-header-cell *matHeaderCellDef>Specialty</th>
                  <td mat-cell *matCellDef="let d">{{ catalog.specialtyName(d.specialtyId) }}</td>
                </ng-container>
                <ng-container matColumnDef="shift">
                  <th mat-header-cell *matHeaderCellDef>Shift</th>
                  <td mat-cell *matCellDef="let d">{{ d.shift }}</td>
                </ng-container>
                <ng-container matColumnDef="days">
                  <th mat-header-cell *matHeaderCellDef>Working days</th>
                  <td mat-cell *matCellDef="let d">{{ shortDays(d.workingDays) }}</td>
                </ng-container>
                <ng-container matColumnDef="sunday">
                  <th mat-header-cell *matHeaderCellDef>Sunday emergencies</th>
                  <td mat-cell *matCellDef="let d">{{ d.coversSundayEmergencies ? 'Yes' : 'No' }}</td>
                </ng-container>
                <ng-container matColumnDef="edit">
                  <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">Edit</span></th>
                  <td mat-cell *matCellDef="let d" class="right">
                    <button mat-button type="button" (click)="edit(d)">Edit</button>
                  </td>
                </ng-container>
                <tr mat-header-row *matHeaderRowDef="columns"></tr>
                <tr mat-row *matRowDef="let row; columns: columns"></tr>
              </table>
            </div>
          }
        }
      </section>
    </div>
  `,
  styles: `.right { text-align: right; } a { color: var(--mat-sys-primary); }`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DoctorsPage {
  private readonly config = inject(AppConfig);
  private readonly dialog = inject(MatDialog);
  protected readonly catalog = inject(CatalogService);

  protected readonly columns = ['name', 'specialty', 'shift', 'days', 'sunday', 'edit'];
  protected readonly doctors = httpResource<Doctor[]>(() => this.config.url('/admin/doctors'));

  protected shortDays(days: DayOfWeek[]): string {
    return days.map((d) => d.slice(0, 3)).join(', ');
  }

  protected edit(doctor: Doctor | null): void {
    DoctorDialogComponent.open(this.dialog, doctor).subscribe((saved) => {
      if (saved !== undefined) {
        this.doctors.reload();
      }
    });
  }

  protected generate(): void {
    GenerateDialogComponent.open(this.dialog);
  }

  protected errorText(error: unknown): string {
    return errorMessage(error);
  }
}
