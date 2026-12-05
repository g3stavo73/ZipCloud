import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { ZipCloudApi } from './zipcloud-api.service';

export const authGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const api = inject(ZipCloudApi);
  const router = inject(Router);

  await auth.ready;
  if (api.forceDemo() || auth.isAuthenticated()) {
    return true;
  }

  return router.createUrlTree(['/login']);
};
