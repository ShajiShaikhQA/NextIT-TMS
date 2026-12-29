import { Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';

import { DeviceUser, userFingers } from 'src/app/core/models/device';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { UserStore } from 'src/app/core/services/user-store.service';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';
import { t } from 'src/app/core/i18n/i18n';

/** Popup from the Devices page: the users stored on one device (live, so pushes from Bridge show up while it is open). */
@Component({
  selector: 'app-device-users',
  imports: [DatePipe, TranslatePipe],
  template: `
    <div class="modal-header">
      <h5 class="modal-title">{{ 'Users on {name}' | t: { name: device()?.name } }} <span class="badge bg-primary-subtle text-primary ms-1">{{ users().length }}</span></h5>
      <button type="button" class="btn-close" [attr.aria-label]="'Close' | t" (click)="modal.dismiss()"></button>
    </div>
    <div class="modal-body p-0">
      @if (users().length === 0) {
        <p class="text-muted p-3 mb-0">{{ 'No users on this device. Enroll one on the device (Punch Terminal), or push one from NextIT Bridge.' | t }}</p>
      } @else {
        <table class="table table-sm table-hover mb-0 align-middle">
          <thead>
            <tr><th class="ps-3">{{ 'User' | t }}</th><th>{{ 'Privilege' | t }}</th><th>{{ 'Credentials' | t }}</th><th>{{ 'Came from' | t }}</th><th class="pe-3">{{ 'Enrolled' | t }}</th></tr>
          </thead>
          <tbody>
            @for (u of users(); track u.pin) {
              <tr>
                <td class="ps-3">
                  <div class="d-flex align-items-center">
                    @if (photo(u.pin); as ph) { <img [src]="ph" alt="" class="me-2" style="width: 32px; height: 32px; border-radius: 50%; object-fit: cover" /> }
                    <div class="lh-sm"><div class="fw-semibold">{{ u.name || '—' }}</div><code class="small">{{ u.pin }}</code></div>
                  </div>
                </td>
                <td>{{ u.privilege | t }}</td>
                <td class="small">{{ credentials(u) }}</td>
                <td>
                  @if (u.source === 'server') {
                    <span class="badge bg-info-subtle text-info">{{ 'From NextIT Bridge' | t }}</span>
                  } @else if (u.uploaded) {
                    <span class="badge bg-success-subtle text-success">{{ 'Enrolled here · sent to Bridge' | t }}</span>
                  } @else {
                    <span class="badge bg-warning-subtle text-warning">{{ 'Enrolled here · waiting to send' | t }}</span>
                  }
                </td>
                <td class="small pe-3">{{ u.enrolledAt | date: 'yyyy-MM-dd HH:mm' }}</td>
              </tr>
            }
          </tbody>
        </table>
      }
    </div>
    <div class="modal-footer">
      <button type="button" class="btn btn-light" (click)="modal.close()">{{ 'Close' | t }}</button>
    </div>
  `
})
export class DeviceUsers {
  protected readonly modal = inject(NgbActiveModal);
  private readonly devices = inject(DeviceStore);
  private readonly people = inject(UserStore);

  /** Set by the opener. */
  deviceId = '';

  protected readonly device = computed(() => this.devices.devices().find((d) => d.id === this.deviceId));
  protected readonly users = computed(() => [...(this.device()?.users ?? [])].sort((a, b) => a.pin.localeCompare(b.pin, undefined, { numeric: true })));

  protected photo(pin: string): string | undefined {
    return this.people.photoOf(pin);
  }

  protected credentials(u: DeviceUser): string {
    const fingers = userFingers(u).length;
    const parts = [
      fingers ? t(fingers > 1 ? '{count} fingers' : '{count} finger', { count: fingers }) : '',
      u.templates['FACE'] ? t('face') : '',
      u.templates['PALM'] ? t('palm') : '',
      u.card ? t('card {number}', { number: u.card }) : '',
      u.password ? t('password') : ''
    ].filter(Boolean);
    return parts.length ? parts.join(', ') : '—';
  }
}
