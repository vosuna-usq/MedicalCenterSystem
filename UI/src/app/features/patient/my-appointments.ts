import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';

import { AppConfig } from '../../core/app-config';
import { Appointment, Page } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { StatusComponent } from '../../shared/status';
import { ClinicDateTimePipe } from '../../shared/time.pipes';

/** The signed-in patient's appointments, newest first. The patient comes from the token (BR-08). */
@Component({
  selector: 'app-my-appointments',
  imports: [MatButtonModule, MatProgressBarModule, MatTableModule, RouterLink, StatusComponent, ClinicDateTimePipe],
  template: `
    <div class="page">
      <header class="page-header">
        <div>
          <h1>My appointments</h1>
          <p>Newest first. Times are on each clinic's local clock.</p>
        </div>
        <div class="actions">
          <button mat-stroked-button type="button" (click)="list.reload()">Refresh</button>
          <a mat-flat-button routerLink="/patient/search">Book an appointment</a>
        </div>
      </header>

      <section class="panel" aria-label="Appointments">
        @if (list.isLoading()) {
          <mat-progress-bar mode="indeterminate" aria-label="Loading appointments" />
        }
        @if (list.error(); as error) {
          <p class="banner bad" role="alert">{{ errorText(error) }}</p>
        } @else if (list.value(); as current) {
          @if (current.items.length === 0) {
            <div class="empty">
              <strong>You have no appointments yet.</strong>
              <a mat-button routerLink="/patient/search">Find a free slot</a>
            </div>
          } @else {
            <div class="table-wrap">
              <table mat-table [dataSource]="current.items">
                <ng-container matColumnDef="when">
                  <th mat-header-cell *matHeaderCellDef>When (clinic time)</th>
                  <td mat-cell *matCellDef="let a" class="nowrap">{{ a.localStart | clinicDateTime: a.timeZone }}</td>
                </ng-container>
                <ng-container matColumnDef="doctor">
                  <th mat-header-cell *matHeaderCellDef>Doctor</th>
                  <td mat-cell *matCellDef="let a">{{ a.doctorName }}<span class="muted sub">{{ a.specialtyName }}</span></td>
                </ng-container>
                <ng-container matColumnDef="location">
                  <th mat-header-cell *matHeaderCellDef>Location</th>
                  <td mat-cell *matCellDef="let a">{{ a.locationName }}</td>
                </ng-container>
                <ng-container matColumnDef="status">
                  <th mat-header-cell *matHeaderCellDef>Status</th>
                  <td mat-cell *matCellDef="let a"><app-status [status]="a.status" /></td>
                </ng-container>
                <ng-container matColumnDef="open">
                  <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">Details</span></th>
                  <td mat-cell *matCellDef="let a" class="right">
                    <a mat-button [routerLink]="['/patient/appointments', a.id]">Details</a>
                  </td>
                </ng-container>
                <tr mat-header-row *matHeaderRowDef="columns"></tr>
                <tr mat-row *matRowDef="let row; columns: columns"></tr>
              </table>
            </div>
            <div class="pager">
              <span class="muted">Page {{ current.page }}</span>
              <button mat-stroked-button type="button" [disabled]="current.page === 1" (click)="page.set(current.page - 1)">Previous</button>
              <button mat-stroked-button type="button" [disabled]="!current.hasMore" (click)="page.set(current.page + 1)">Next</button>
            </div>
          }
        }
      </section>
    </div>
  `,
  styles: `
    .sub { display: block; font: var(--mat-sys-body-small); }
    .right { text-align: right; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MyAppointmentsPage {
  private readonly config = inject(AppConfig);

  protected readonly columns = ['when', 'doctor', 'location', 'status', 'open'];
  protected readonly page = signal(1);
  protected readonly list = httpResource<Page<Appointment>>(() => ({
    url: this.config.url('/appointments/mine'),
    params: { page: this.page(), pageSize: 20 },
  }));

  protected errorText(error: unknown): string {
    return errorMessage(error);
  }
}
