import { Routes } from '@angular/router';
import { adminGuard, authGuard, superAdminGuard } from './core/auth.guard';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./pages/login/login').then(m => m.LoginPage) },
  { path: 'embed', loadComponent: () => import('./pages/embed/embed').then(m => m.EmbedPage) },
  { path: 'ask', canActivate: [authGuard], loadComponent: () => import('./pages/ask/ask').then(m => m.AskPage) },
  { path: 'documents', canActivate: [authGuard], loadComponent: () => import('./pages/documents/documents').then(m => m.DocumentsPage) },
  { path: 'connectors', canActivate: [adminGuard], loadComponent: () => import('./pages/connectors/connectors').then(m => m.ConnectorsPage) },
  { path: 'acl', canActivate: [adminGuard], loadComponent: () => import('./pages/acl/acl').then(m => m.AclPage) },
  { path: 'audit', canActivate: [adminGuard], loadComponent: () => import('./pages/audit/audit').then(m => m.AuditPage) },
  { path: 'tenants', canActivate: [superAdminGuard], loadComponent: () => import('./pages/tenants/tenants').then(m => m.TenantsPage) },
  { path: '', pathMatch: 'full', redirectTo: 'ask' },
  { path: '**', redirectTo: 'ask' },
];
