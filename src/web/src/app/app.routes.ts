import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';

export const routes: Routes = [
  {
    path: 'forgot-password',
    loadComponent: () => import('./features/recovery/forgot-password.page').then((m) => m.ForgotPasswordPage),
  },
  {
    path: 'reset-password',
    loadComponent: () => import('./features/recovery/reset-password.page').then((m) => m.ResetPasswordPage),
  },
  {
    path: 'login',
    loadComponent: () => import('./features/session/login.page').then((m) => m.LoginPage),
  },
  {
    path: 'profile',
    canActivate: [authGuard],
    loadComponent: () => import('./features/profile/profile.page').then((m) => m.ProfilePage),
  },
  {
    path: 'admin/users',
    canActivate: [authGuard],
    loadComponent: () => import('./features/admin/user-list.page').then((m) => m.UserListPage),
  },
  {
    path: 'admin/users/:id',
    canActivate: [authGuard],
    loadComponent: () => import('./features/admin/user-detail.page').then((m) => m.UserDetailPage),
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
