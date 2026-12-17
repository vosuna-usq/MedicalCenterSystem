import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';

import { addDays } from '../core/clinic-time';
import { LocalDatePipe } from './time.pipes';

/**
 * Previous / this / next week. The API answers "this week" in the clinic's zone when no week is given, so the
 * component only steps from the week it was shown and never computes "today" in the browser's zone.
 */
@Component({
  selector: 'app-week-nav',
  imports: [MatButtonModule, LocalDatePipe],
  template: `
    <div class="week-nav">
      <button mat-stroked-button type="button" (click)="weekChange.emit(step(-7))" [disabled]="!weekStart()">Previous week</button>
      <button mat-button type="button" (click)="weekChange.emit(null)">This week</button>
      <button mat-stroked-button type="button" (click)="weekChange.emit(step(7))" [disabled]="!weekStart()">Next week</button>
      @if (weekStart(); as start) {
        @if (weekEnd(); as end) {
          <span class="range">{{ start | localDate }} – {{ end | localDate }} · {{ timeZone() }}</span>
        }
      }
    </div>
  `,
  styles: `
    .week-nav { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
    .range { margin-left: 8px; color: var(--app-muted); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class WeekNavComponent {
  readonly weekStart = input<string | null>(null);
  readonly weekEnd = input<string | null>(null);
  readonly timeZone = input('');
  /** The Monday to show, or null for the clinic's current week. */
  readonly weekChange = output<string | null>();

  protected step(days: number): string | null {
    const start = this.weekStart();
    return start === null ? null : addDays(start, days);
  }
}
