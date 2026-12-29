import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.requiresBootstrap()) {
    return router.createUrlTree(['/inicio']);
  }

  return auth.isAuthenticated() ? true : router.createUrlTree(['/entrar']);
};

export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.requiresBootstrap()) {
    return router.createUrlTree(['/inicio']);
  }

  return auth.isAuthenticated() ? router.createUrlTree(['/']) : true;
};

export const bootstrapGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return auth.requiresBootstrap() ? true : router.createUrlTree(['/entrar']);
};
