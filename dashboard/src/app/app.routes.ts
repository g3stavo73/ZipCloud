import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';

export const routes: Routes = [
  {
    path: 'login',
    title: 'Sign in · ZipCloud',
    loadComponent: () => import('./pages/login/login').then((m) => m.LoginPage),
  },
  {
    path: 'auth/callback',
    title: 'Signing in · ZipCloud',
    loadComponent: () =>
      import('./pages/auth-callback/auth-callback').then((m) => m.AuthCallbackPage),
  },
  {
    path: '',
    pathMatch: 'full',
    title: 'Overview · ZipCloud',
    canActivate: [authGuard],
    loadComponent: () => import('./pages/overview/overview').then((m) => m.OverviewPage),
  },
  {
    path: 'compute',
    title: 'Compute · ZipCloud',
    canActivate: [authGuard],
    loadComponent: () => import('./pages/compute/compute').then((m) => m.ComputePage),
  },
  {
    path: 'machines',
    title: 'Machines · ZipCloud',
    canActivate: [authGuard],
    loadComponent: () => import('./pages/machines/machines').then((m) => m.MachinesPage),
  },
  {
    path: 'jobs',
    title: 'Jobs · ZipCloud',
    canActivate: [authGuard],
    loadComponent: () => import('./pages/jobs/jobs').then((m) => m.JobsPage),
  },
  {
    path: 'billing',
    title: 'Billing · ZipCloud',
    canActivate: [authGuard],
    loadComponent: () => import('./pages/billing/billing').then((m) => m.BillingPage),
  },
  {
    path: 'settings',
    title: 'Settings · ZipCloud',
    canActivate: [authGuard],
    loadComponent: () => import('./pages/settings/settings').then((m) => m.SettingsPage),
  },
  { path: '**', redirectTo: '' },
];
