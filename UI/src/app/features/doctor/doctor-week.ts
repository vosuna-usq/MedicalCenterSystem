import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatProgressBarModule } from '@angular/material/progress-bar';

import { AppConfig } from '../../core/app-config';
import { DoctorWeek } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { toParams } from '../../core/params';
import { StatusComponent } from '../../shared/status';
import { ClinicTimePipe, LocalDatePipe } from '../../shared/time.pipes';
import { WeekNavComponent } from '../../shared/week-nav';

/** The doctor's own week, grouped by day, with each booked patient's name and status only (BR-08). */
@Component({
  selector: 'app-doctor-week',
  imports: [MatProgressBarModule, StatusComponent, ClinicTimePipe, LocalDatePipe, WeekNavComponent],
  template: `
    <div class="page">
      <header class="page-header">
        <div>
          <h1>My week</h1>
          <p>{{ summary() }}</p>
        </div>
      </header>

      <app-week-nav
        [weekStart]="week()?.weekStart ?? null"
        [weekEnd]="week()?.weekEnd ?? null"
        [timeZone]="week()?.timeZone ?? ''"
        (weekChange)="weekStart.set($event)"
      />

      @if (schedule.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading the week" />
      }
      @if (schedule.error(); as error) {
        <p class="banner bad" role="alert">{{ errorText(error) }}</p>
      } @else if (week(); as w) {
        <div class="week">
          @for (day of w.days; track day.date) {
            <section class="day" [class.off]="day.isDayOff" [attr.aria-label]="day.date | localDate: 'long'">
              <h2>{{ day.date | localDate: 'long' }}
                @if (day.isDayOff) { <span class="tag">Day off</span> }
              </h2>
              @if (day.slots.length === 0) {
                <p class="none">{{ day.isDayOff ? 'No appointments: day off.' : 'No slots.' }}</p>
              } @else {
                <ul class="slots">
                  @for (entry of day.slots; track entry.slot.id) {
                    <li class="slot" [class.booked]="entry.appointment" [class.closed]="!entry.appointment && !entry.slot.isBookable">
                      <span class="time">{{ entry.slot.localStart | clinicTime: w.timeZone }}</span>
                      @if (entry.appointment; as appointment) {
                        <span class="who"><span>{{ appointment.patientName }}</span><app-status [status]="appointment.status" /></span>
                      } @else {
                        <span class="muted">{{ entry.slot.isBookable ? 'Free' : 'Unavailable' }}</span>
                      }
                    </li>
                  }
                </ul>
              }
            </section>
          }
        </div>
      }
    </div>
  `,
  styleUrl: '../../shared/week.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DoctorWeekPage {
  private readonly config = inject(AppConfig);

  /** The Monday to show; null asks the API for the clinic's current week. */
  protected readonly weekStart = signal<string | null>(null);
  protected readonly schedule = httpResource<DoctorWeek>(() => ({
    url: this.config.url('/doctor/schedule'),
    params: toParams({ weekStart: this.weekStart() }),
  }));
  protected readonly week = computed(() => (this.schedule.hasValue() ? this.schedule.value() : null));

  protected readonly summary = computed(() => {
    const w = this.week();
    if (w === null) {
      return 'Your appointments, on the clinic clock.';
    }
    const booked = w.days.flatMap((d) => d.slots).filter((s) => s.appointment !== null).length;
    return `${booked} booked ${booked === 1 ? 'appointment' : 'appointments'} in this week, on the clinic clock.`;
  });

  protected errorText(error: unknown): string {
    return errorMessage(error);
  }
}
