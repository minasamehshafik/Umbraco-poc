import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

const AUTH_ENDPOINTS = '/api/v1/auth/';

/** Adds the member access token to the member API and the Delivery API, and retries once after a refresh. */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const isMemberApi = req.url.includes('/api/v1/');
  const isDeliveryApi = req.url.includes('/umbraco/delivery/api/');
  if (!isMemberApi && !isDeliveryApi) {
    return next(req);
  }

  const auth = inject(AuthService);
  const isAuthEndpoint = req.url.includes(AUTH_ENDPOINTS) && !req.url.includes(`${AUTH_ENDPOINTS}me`);
  const withToken = (request: HttpRequest<unknown>) => {
    const token = auth.accessToken();
    return token && !isAuthEndpoint ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;
  };

  return next(withToken(req)).pipe(
    catchError((error: unknown) => {
      const expired =
        error instanceof HttpErrorResponse && error.status === 401 && !!auth.accessToken() && !isAuthEndpoint;
      if (!expired) {
        return throwError(() => error);
      }

      return auth.refresh().pipe(switchMap((ok) => (ok ? next(withToken(req)) : throwError(() => error))));
    }),
  );
};
