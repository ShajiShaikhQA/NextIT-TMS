import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
  { path: 'dashboard', title: 'Dashboard', loadComponent: () => import('./features/dashboard/dashboard').then(m => m.Dashboard) },
  { path: 'devices', title: 'Devices', loadComponent: () => import('./features/devices/devices').then(m => m.Devices) },
  { path: 'fleet', title: 'Fleet Control', loadComponent: () => import('./features/fleet/fleet').then(m => m.Fleet) },
  { path: 'verification', title: 'Verification', loadComponent: () => import('./features/verification/verification').then(m => m.Verification) },
  { path: 'scenarios', title: 'Scenarios', loadComponent: () => import('./features/scenarios/scenarios').then(m => m.Scenarios) },
  { path: 'access-control', title: 'Access Control', loadComponent: () => import('./features/access-control/access-control').then(m => m.AccessControl) },
  { path: 'protocol', title: 'Protocol', loadComponent: () => import('./features/protocol/protocol').then(m => m.Protocol) },
  { path: '**', redirectTo: 'dashboard' },
];
