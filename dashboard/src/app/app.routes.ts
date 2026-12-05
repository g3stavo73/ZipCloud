import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Overview · ZipCloud',
    loadComponent: () => import('./pages/overview/overview').then((m) => m.OverviewPage),
  },
  {
    path: 'machines',
    title: 'Machines · ZipCloud',
    loadComponent: () => import('./pages/machines/machines').then((m) => m.MachinesPage),
  },
  {
    path: 'jobs',
    title: 'Jobs · ZipCloud',
    loadComponent: () => import('./pages/jobs/jobs').then((m) => m.JobsPage),
  },
  {
    path: 'billing',
    title: 'Billing · ZipCloud',
    loadComponent: () => import('./pages/billing/billing').then((m) => m.BillingPage),
  },
  {
    path: 'settings',
    title: 'Settings · ZipCloud',
    loadComponent: () => import('./pages/settings/settings').then((m) => m.SettingsPage),
  },
  { path: '**', redirectTo: '' },
];
