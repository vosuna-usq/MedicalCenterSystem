import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';

import { AppConfig } from './app-config';
import { LoginResponse, Me, Role } from './models';

interface Session {
  token: string;
  expiresAt: number;
  user: Me & { role: Role };
}

const MAX_TIMEOUT_MS = 2_147_483_647;

/** Where each role lands after signing in. */
export function homeFor(role: Role): string {
  switch (role) {
    case 'Patient':
      return '/patient/search';
    case 'Doctor':
      return '/doctor/schedule';
    case 'Administrator':
      return '/admin/doctors';
  }
}

/**
 * The signed-in session (ADR-0005). The token lives in this signal only, never in localStorage or a cookie, so an
 * injected script can't read it back from storage and a page reload signs the user out. There is no refresh token:
 * the session ends when the token expires (60 minutes).
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfig);
  private readonly router = inject(Router);
  private readonly session = signal<Session | null>(null);
  private expiryTimer: ReturnType<typeof setTimeout> | undefined;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly role = computed(() => this.session()?.user.role ?? null);

  token(): string | null {
    return this.session()?.token ?? null;
  }

  /** Signs in and returns the role's home. Rejects with the HttpErrorResponse on 401/429. */
  async signIn(email: string, password: string): Promise<string> {
    const login = await firstValueFrom(
      this.http.post<LoginResponse>(this.config.url('/auth/login'), { email, password }),
    );
    // The token isn't stored yet, so pass it explicitly; the interceptor leaves an existing header alone.
    const me = await firstValueFrom(
      this.http.get<Me>(this.config.url('/auth/me'), {
        headers: { Authorization: `Bearer ${login.accessToken}` },
      }),
    );
    const role = me.role;
    if (role === null) {
      throw new Error('The account has no role.');
    }

    const expiresAt = Date.parse(login.expiresAtUtc);
    if (Number.isNaN(expiresAt)) {
      throw new Error('The sign-in answer has no valid expiry.');
    }
    this.session.set({ token: login.accessToken, expiresAt, user: { ...me, role } });
    this.scheduleExpiry(expiresAt);
    return homeFor(role);
  }

  /** Forgets the token. `expired` tells the sign-in page to explain why the user is back there. */
  signOut(reason?: 'expired'): void {
    clearTimeout(this.expiryTimer);
    this.session.set(null);
    void this.router.navigate(['/login'], { queryParams: reason ? { reason } : {} });
  }

  private scheduleExpiry(expiresAt: number): void {
    clearTimeout(this.expiryTimer);
    const remaining = expiresAt - Date.now();
    // setTimeout fires at once past 2^31-1 ms (~24.8 days): wait at most that long, then check again.
    this.expiryTimer = setTimeout(
      () => {
        if (Date.now() >= expiresAt) {
          this.signOut('expired');
        } else {
          this.scheduleExpiry(expiresAt);
        }
      },
      Math.min(Math.max(0, remaining), MAX_TIMEOUT_MS),
    );
  }
}
