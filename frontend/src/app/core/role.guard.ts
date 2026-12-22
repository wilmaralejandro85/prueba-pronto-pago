import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

export const roleGuard = (expectedRole: 'SUPPLIER' | 'OPERATOR'): CanActivateFn => () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  const token = auth.getToken();
  const role = (auth.getRole() ?? '').trim().toUpperCase();

  if (!token) {
    return router.createUrlTree(['/login']);
  }

  if (role !== expectedRole) {
    return router.createUrlTree(['/login']);
  }

  return true;
};