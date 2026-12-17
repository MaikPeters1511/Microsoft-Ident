import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';
import { startGuard } from './core/start.guard';

export const routes: Routes = [
  { path: '', pathMatch: 'full', canActivate: [startGuard], children: [] },
  {
    path: 'forgot-password',
    title: 'forgot.title',
    loadComponent: () => import('./features/recovery/forgot-password.page').then((m) => m.ForgotPasswordPage),
  },
  {
    path: 'reset-password',
    title: 'reset.title',
    loadComponent: () => import('./features/recovery/reset-password.page').then((m) => m.ResetPasswordPage),
  },
  {
    path: 'login',
    title: 'login.title',
    data: { aurora: true },
    loadComponent: () => import('./features/session/login.page').then((m) => m.LoginPage),
  },
  {
    path: 'profile',
    title: 'profile.title',
    canActivate: [authGuard],
    loadComponent: () => import('./features/profile/profile.page').then((m) => m.ProfilePage),
  },
  {
    path: 'admin/users',
    title: 'admin.title',
    canActivate: [authGuard],
    loadComponent: () => import('./features/admin/user-list.page').then((m) => m.UserListPage),
  },
  {
    path: 'admin/users/:id',
    title: 'admin.detailTitle',
    canActivate: [authGuard],
    loadComponent: () => import('./features/admin/user-detail.page').then((m) => m.UserDetailPage),
  },
  {
    path: 'settings',
    title: 'settings.title',
    canActivate: [authGuard],
    loadComponent: () => import('./features/settings/settings.page').then((m) => m.SettingsPage),
  },
  {
    path: 'register',
    title: 'register.title',
    data: { aurora: true },
    loadComponent: () => import('./features/registration/register.page').then((m) => m.RegisterPage),
  },
  {
    path: 'cancel-deletion',
    title: 'cancelDeletion.title',
    loadComponent: () => import('./features/session/cancel-deletion.page').then((m) => m.CancelDeletionPage),
  },
  {
    path: 'confirm-email',
    title: 'confirm.title',
    loadComponent: () => import('./features/registration/confirm-email.page').then((m) => m.ConfirmEmailPage),
  },
];
