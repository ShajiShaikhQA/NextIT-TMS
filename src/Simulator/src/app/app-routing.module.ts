// Angular Import
import { NgModule } from '@angular/core';
import { Routes, RouterModule } from '@angular/router';

// project import
import { AdminComponent } from './theme/layout/admin/admin.component';

const routes: Routes = [
  {
    path: '',
    component: AdminComponent,
    children: [
      { path: '', redirectTo: '/dashboard', pathMatch: 'full' },

      // Simulator (Phase 1)
      { path: 'dashboard', loadComponent: () => import('./features/dashboard/dashboard').then((c) => c.Dashboard) },
      { path: 'devices', loadComponent: () => import('./features/devices/devices').then((c) => c.Devices) },
      { path: 'fleet', loadComponent: () => import('./features/fleet/fleet').then((c) => c.Fleet) },
      { path: 'users', loadComponent: () => import('./features/users/users').then((c) => c.Users) },
      { path: 'terminal', loadComponent: () => import('./features/verification/verification').then((c) => c.Verification) },
      { path: 'verification', redirectTo: '/terminal', pathMatch: 'full' }, // old name
      { path: 'scenarios', loadComponent: () => import('./features/scenarios/scenarios').then((c) => c.Scenarios) },
      { path: 'access-control', loadComponent: () => import('./features/access-control/access-control').then((c) => c.AccessControl) },
      { path: 'protocol', loadComponent: () => import('./features/protocol/protocol').then((c) => c.Protocol) },

      // UI Kit (theme reference pages)
      { path: 'component', loadChildren: () => import('./demo/ui-element/ui-basic.module').then((m) => m.UiBasicModule) },
      { path: 'forms', loadComponent: () => import('./demo/forms/form-elements/form-elements.component').then((c) => c.FormElementsComponent) },
      { path: 'tables', loadComponent: () => import('./demo/tables/tbl-bootstrap/tbl-bootstrap.component').then((c) => c.TblBootstrapComponent) }
    ]
  },
  { path: '**', redirectTo: '/dashboard' }
];

@NgModule({
  imports: [RouterModule.forRoot(routes)],
  exports: [RouterModule]
})
export class AppRoutingModule {}
