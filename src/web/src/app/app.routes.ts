import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: 'register',
    loadComponent: () => import('./features/registration/register.page').then((m) => m.RegisterPage),
  },
  {
    path: 'confirm-email',
    loadComponent: () => import('./features/registration/confirm-email.page').then((m) => m.ConfirmEmailPage),
  },
];
