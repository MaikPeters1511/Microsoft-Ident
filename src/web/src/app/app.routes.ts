import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';

export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./features/session/login.page').then((m) => m.LoginPage),
  },
  {
    path: 'profile',
    canActivate: [authGuard],
    loadComponent: () => import('./features/session/profile.page').then((m) => m.ProfilePage),
  },
  {
    path: 'register',
    loadComponent: () => import('./features/registration/register.page').then((m) => m.RegisterPage),
  },
  {
    path: 'confirm-email',
    loadComponent: () => import('./features/registration/confirm-email.page').then((m) => m.ConfirmEmailPage),
  },
];
