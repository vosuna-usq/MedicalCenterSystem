import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { AppointmentStatus } from '../core/models';

const LABELS: Readonly<Record<AppointmentStatus, string>> = {
  PendingEligibility: 'Awaiting insurance',
  Confirmed: 'Confirmed',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
  Rejected: 'Not covered',
  Expired: 'Expired',
};

const TONES: Readonly<Record<AppointmentStatus, 'ok' | 'warn' | 'bad' | 'neutral'>> = {
  PendingEligibility: 'warn',
  Confirmed: 'ok',
  Completed: 'neutral',
  Cancelled: 'neutral',
  Rejected: 'bad',
  Expired: 'bad',
};

export function statusLabel(status: AppointmentStatus): string {
  return LABELS[status];
}

export const ALL_STATUSES = Object.keys(LABELS) as AppointmentStatus[];

/** An appointment's status as a small tinted label; the text carries the meaning, the colour only supports it. */
@Component({
  selector: 'app-status',
  template: `<span class="status" [class]="tone()">{{ label() }}</span>`,
  styles: `
    .status { display: inline-block; padding: 2px 10px; border-radius: 999px; font: var(--mat-sys-label-medium); white-space: nowrap; }
    .ok { background: var(--app-ok-bg); color: var(--app-ok); }
    .warn { background: var(--app-warn-bg); color: var(--app-warn); }
    .bad { background: var(--app-bad-bg); color: var(--app-bad); }
    .neutral { background: var(--mat-sys-surface-container-high); color: var(--mat-sys-on-surface-variant); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatusComponent {
  readonly status = input.required<AppointmentStatus>();
  protected readonly label = computed(() => LABELS[this.status()]);
  protected readonly tone = computed(() => `status ${TONES[this.status()]}`);
}
