import { inject } from '@angular/core';
import { CanActivateFn, Router, RouterStateSnapshot } from '@angular/router';
import { AuthService } from './auth.service';

/** Sends anonymous visitors to the login page and remembers where they were going. */
export const memberGuard: CanActivateFn = (_route, state) =>
  inject(AuthService).isLoggedIn() || toLogin(state);

/** Writers, editors, and admins. A signed-in member without the role goes home. */
export const writerGuard: CanActivateFn = (_route, state) => roleGuard(state, inject(AuthService).canWrite());

/** Admins only. */
export const adminGuard: CanActivateFn = (_route, state) => roleGuard(state, inject(AuthService).isAdmin());

function roleGuard(state: RouterStateSnapshot, allowed: boolean) {
  if (allowed) {
    return true;
  }

  if (!inject(AuthService).isLoggedIn()) {
    return toLogin(state);
  }

  return inject(Router).createUrlTree(['/']);
}

function toLogin(state: RouterStateSnapshot) {
  return inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
}
