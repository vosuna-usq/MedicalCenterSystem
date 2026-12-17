import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatToolbarModule } from '@angular/material/toolbar';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

import { AuthService } from './core/auth.service';
import { CatalogService } from './core/catalog.service';
import { Role } from './core/models';

const NAV: Readonly<Record<Role, readonly { path: string; label: string }[]>> = {
  Patient: [
    { path: '/patient/search', label: 'Book' },
    { path: '/patient/appointments', label: 'My appointments' },
  ],
  Doctor: [{ path: '/doctor/schedule', label: 'My week' }],
  Administrator: [
    { path: '/admin/doctors', label: 'Doctors' },
    { path: '/admin/appointments', label: 'Appointments' },
  ],
};

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatToolbarModule, MatButtonModule],
  template: `
    @if (role(); as current) {
      <mat-toolbar class="bar">
        <a class="brand" routerLink="/">Medical Center</a>
        <nav aria-label="Main">
          @for (item of nav(); track item.path) {
            <a mat-button [routerLink]="item.path" routerLinkActive="active" ariaCurrentWhenActive="page">{{ item.label }}</a>
          }
        </nav>
        <span class="spacer"></span>
        <span class="who">
          {{ current }}@if (catalog.myLocation(); as location) { · {{ location.name }} }
        </span>
        <button mat-button type="button" (click)="auth.signOut()">Sign out</button>
      </mat-toolbar>
    }
    <main>
      <router-outlet />
    </main>
  `,
  styles: `
    .bar {
      background: var(--mat-sys-surface);
      border-bottom: 1px solid var(--mat-sys-outline-variant);
      gap: 8px;
      position: sticky;
      top: 0;
      z-index: 2;
    }
    .brand { font: var(--mat-sys-title-medium); color: var(--mat-sys-primary); text-decoration: none; margin-right: 16px; }
    nav { display: flex; gap: 4px; }
    .active { background: var(--mat-sys-secondary-container); }
    .spacer { flex: 1; }
    .who { font: var(--mat-sys-body-small); color: var(--app-muted); }
    @media (max-width: 720px) { .who { display: none; } .brand { margin-right: 0; } }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly auth = inject(AuthService);
  protected readonly catalog = inject(CatalogService);
  protected readonly role = this.auth.role;
  protected readonly nav = computed(() => {
    const current = this.role();
    return current === null ? [] : NAV[current];
  });
}
