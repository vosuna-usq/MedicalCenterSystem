import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';

import { AuthService } from '../../core/auth.service';
import { errorMessage } from '../../core/problem';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <section class="login panel">
      <h1>Medical Center</h1>
      <p class="muted">Sign in to book or manage appointments.</p>

      @if (reason() === 'expired' && !error()) {
        <p class="banner warn" role="status">Your session ended. Please sign in again.</p>
      }
      @if (error(); as message) {
        <p class="banner bad" role="alert">{{ message }}</p>
      }

      <form [formGroup]="form" (ngSubmit)="submit()">
        <mat-form-field appearance="outline">
          <mat-label>E-mail</mat-label>
          <input matInput formControlName="email" type="email" autocomplete="username" required />
          @if (form.controls.email.hasError('email')) {
            <mat-error>Enter a valid e-mail address.</mat-error>
          }
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>Password</mat-label>
          <input matInput formControlName="password" type="password" autocomplete="current-password" required />
        </mat-form-field>
        <button mat-flat-button type="submit" [disabled]="busy()">{{ busy() ? 'Signing in…' : 'Sign in' }}</button>
      </form>
    </section>
  `,
  styles: `
    :host { display: grid; place-items: center; min-height: 100vh; padding: 16px; box-sizing: border-box; }
    .login { width: min(400px, 100%); box-sizing: border-box; padding: 32px; display: grid; gap: 12px; }
    .login p { margin: 0; }
    form { display: grid; gap: 4px; margin-top: 8px; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** `?reason=expired` when the session ended on its own. */
  readonly reason = input<string>();

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    password: ['', [Validators.required, Validators.maxLength(128)]],
  });

  protected async submit(): Promise<void> {
    // A pasted address often carries a trailing space; trim before the e-mail validator judges it.
    const email = this.form.controls.email;
    email.setValue(email.value.trim());
    if (this.form.invalid || this.busy()) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const { email, password } = this.form.getRawValue();
      const home = await this.auth.signIn(email, password);
      await this.router.navigateByUrl(home);
    } catch (e: unknown) {
      this.error.set(
        e instanceof HttpErrorResponse && e.status === 401 ? 'The e-mail or password is not correct.' : errorMessage(e),
      );
      this.form.controls.password.reset();
    } finally {
      this.busy.set(false);
    }
  }
}
