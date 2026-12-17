import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, linkedSignal, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';

import { AppConfig } from '../../core/app-config';
import { Appointment } from '../../core/models';
import { errorMessage } from '../../core/problem';
import { clock } from '../../shared/clock';
import { ConfirmDialogComponent } from '../../shared/confirm-dialog';
import { StatusComponent } from '../../shared/status';
import { ClinicDateTimePipe } from '../../shared/time.pipes';
import { PatientApi } from './patient.api';

/** How often a pending booking is checked. The API's worker asks the insurer again every 30 s (ADR-0004). */
export const PENDING_POLL_MS = 5000;

/** One appointment. A booking awaiting the insurer is followed here until it is confirmed, rejected or expires. */
@Component({
  selector: 'app-appointment-detail',
  imports: [MatButtonModule, MatProgressBarModule, RouterLink, StatusComponent, ClinicDateTimePipe],
  templateUrl: './appointment-detail.html',
  styles: `
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 8px 24px; margin: 0; }
    dt { color: var(--app-muted); }
    dd { margin: 0; }
    .back { justify-self: start; }
    .pending-actions { margin-top: 8px; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AppointmentDetailPage {
  private readonly config = inject(AppConfig);
  private readonly api = inject(PatientApi);
  private readonly dialog = inject(MatDialog);

  /** Route parameter. */
  readonly id = input.required<string>();
  /** `?booked=confirmed|pending` right after booking. */
  readonly booked = input<string>();

  protected readonly appointment = httpResource<Appointment>(() =>
    this.config.url(`/appointments/${encodeURIComponent(this.id())}`),
  );
  /**
   * The last appointment the API returned. A failed check leaves the resource in its error state; keeping the last
   * good value keeps the page, and the polling that depends on its status, going until a check succeeds.
   */
  protected readonly current = linkedSignal<Appointment | undefined, Appointment | null>({
    source: () => (this.appointment.hasValue() ? this.appointment.value() : undefined),
    computation: (latest, previous) => latest ?? previous?.value ?? null,
  });
  private readonly now = clock();
  private readonly status = computed(() => this.current()?.status);

  protected readonly cancelling = signal(false);
  protected readonly actionError = signal<string | null>(null);

  protected readonly canCancel = computed(() => {
    const a = this.current();
    return (
      a !== null &&
      (a.status === 'Confirmed' || a.status === 'PendingEligibility') &&
      Date.parse(a.startsAtUtc) > this.now()
    );
  });

  constructor() {
    // Polls only while pending; the computed status changes once, so the timer is set up and torn down once.
    effect((onCleanup) => {
      if (this.status() !== 'PendingEligibility') {
        return;
      }
      const timer = setInterval(() => {
        this.appointment.reload();
      }, PENDING_POLL_MS);
      onCleanup(() => {
        clearInterval(timer);
      });
    });
  }

  protected checkNow(): void {
    this.appointment.reload();
  }

  protected errorText(error: unknown): string {
    return errorMessage(error);
  }

  protected cancel(appointment: Appointment): void {
    ConfirmDialogComponent.ask(this.dialog, {
      title: 'Cancel this appointment?',
      message: `With ${appointment.doctorName} at ${appointment.locationName}. The slot is released for other patients at once.`,
      confirm: 'Cancel appointment',
    }).subscribe((confirmed) => {
      if (!confirmed) {
        return;
      }
      this.cancelling.set(true);
      this.actionError.set(null);
      this.api.cancel(appointment.id).subscribe({
        next: (updated) => {
          this.cancelling.set(false);
          this.appointment.set(updated);
        },
        error: (error: unknown) => {
          this.cancelling.set(false);
          this.actionError.set(errorMessage(error));
          this.appointment.reload();
        },
      });
    });
  }
}
