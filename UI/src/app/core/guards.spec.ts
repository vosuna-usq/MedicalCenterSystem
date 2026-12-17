import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';

import { AuthService } from './auth.service';
import { roleGuard, signedOutGuard } from './guards';
import { Role } from './models';

describe('guards', () => {
  let role: Role | null;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: AuthService, useValue: { role: () => role } }],
    });
  });

  function run(guard: ReturnType<typeof roleGuard>): unknown {
    return TestBed.runInInjectionContext(() => guard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));
  }

  function url(result: unknown): string {
    return TestBed.inject(Router).serializeUrl(result as UrlTree);
  }

  it('lets the matching role through', () => {
    role = 'Doctor';
    expect(run(roleGuard('Doctor'))).toBe(true);
  });

  it('sends another role to its own home', () => {
    role = 'Patient';
    expect(url(run(roleGuard('Administrator')))).toBe('/patient/search');
  });

  it('sends a signed-out user to the sign-in page', () => {
    role = null;
    expect(url(run(roleGuard('Patient')))).toBe('/login');
  });

  it('keeps a signed-in user off the sign-in page', () => {
    role = 'Administrator';
    expect(url(run(signedOutGuard))).toBe('/admin/doctors');
  });
});
