import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';

import { AppConfig } from './app-config';
import { AuthService } from './auth.service';

/**
 * Adds the bearer token to API requests only, so it never leaks to another host. A 401 from the API while signed in
 * means the token expired or was rejected: the session ends and the user signs in again.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const config = inject(AppConfig);
  const auth = inject(AuthService);
  const token = auth.token();
  const toApi = config.isApiUrl(request.url);

  const outgoing =
    token !== null && toApi && !request.headers.has('Authorization')
      ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
      : request;

  return next(outgoing).pipe(
    catchError((error: unknown) => {
      if (toApi && token !== null && error instanceof HttpErrorResponse && error.status === 401) {
        auth.signOut('expired');
      }
      return throwError(() => error);
    }),
  );
};
