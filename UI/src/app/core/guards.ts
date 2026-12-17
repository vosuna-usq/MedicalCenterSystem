import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService, homeFor } from './auth.service';
import { Role } from './models';

/**
 * Routes for one role. This only shapes navigation: the API enforces every rule itself (BR-08), so a user who
 * bypasses the guard still gets 403.
 */
export function roleGuard(role: Role): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const current = auth.role();
    if (current === null) {
      return router.createUrlTree(['/login']);
    }
    return current === role ? true : router.createUrlTree([homeFor(current)]);
  };
}

/** The sign-in page, for signed-out users only. */
export const signedOutGuard: CanActivateFn = () => {
  const current = inject(AuthService).role();
  return current === null ? true : inject(Router).createUrlTree([homeFor(current)]);
};

/** The root URL: the user's home, or the sign-in page. */
export const homeRedirectGuard: CanActivateFn = () => {
  const current = inject(AuthService).role();
  return inject(Router).createUrlTree([current === null ? '/login' : homeFor(current)]);
};
