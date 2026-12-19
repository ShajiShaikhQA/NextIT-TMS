import { Component } from '@angular/core';
import { SharedModule } from 'src/app/theme/shared/shared.module';
import { UsersTable } from './users-table';

/** Users menu: every simulator user and the devices they are on. */
@Component({
  selector: 'app-users',
  imports: [SharedModule, UsersTable],
  template: `
    <div class="row">
      <div class="col-sm-12">
        <app-card [hidHeader]="true" blockClass="p-0">
          <div class="px-3 pt-3">
            <h5 class="mb-1">Users</h5>
            <p class="text-muted small mb-0">
              People who can stand at the devices: users enrolled on a device, users sent by NextIT Bridge, and users added here.
              The <strong>Devices</strong> column shows which devices each user is stored on.
            </p>
          </div>
          <app-users-table />
        </app-card>
      </div>
    </div>
  `
})
export class Users {}
