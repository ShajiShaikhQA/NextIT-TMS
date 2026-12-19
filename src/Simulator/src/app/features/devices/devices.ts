import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { NgbModal } from '@ng-bootstrap/ng-bootstrap';

import { SharedModule } from 'src/app/theme/shared/shared.module';
import { DIRECTION_LABELS, DeviceType, STATE_BADGE, VirtualDevice, deviceState, kindLabel } from 'src/app/core/models/device';
import { deviceClock } from 'src/app/core/models/device-clock';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { AttendanceService } from 'src/app/core/services/attendance.service';
import { DeviceForm } from './device-form/device-form';
import { ConfirmDelete } from './confirm-delete/confirm-delete';
import { DeviceUsers } from './device-users/device-users';

@Component({
  selector: 'app-devices',
  imports: [SharedModule, FormsModule],
  templateUrl: './devices.html'
})
export class Devices {
  protected readonly store = inject(DeviceStore);
  protected readonly attendance = inject(AttendanceService);
  private readonly modals = inject(NgbModal);

  protected readonly directionLabels = DIRECTION_LABELS;
  protected readonly stateBadge = STATE_BADGE;
  protected readonly state = deviceState;
  protected readonly kindLabel = kindLabel;
  protected readonly search = signal('');
  protected readonly typeFilter = signal<'' | DeviceType>('');

  /** Ticks every second so the device clocks move. */
  protected readonly now = signal(Date.now());

  protected readonly filtered = computed(() => {
    const q = this.search().trim().toLowerCase();
    const type = this.typeFilter();
    return this.store
      .devices()
      .filter((d) => !type || d.type === type)
      .filter((d) => !q || [d.name, d.serialNumber, d.location, d.ipAddress].some((v) => v.toLowerCase().includes(q)));
  });

  constructor() {
    const timer = setInterval(() => this.now.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  protected clock(d: VirtualDevice): string {
    return deviceClock(d, this.now());
  }

  protected showUsers(d: VirtualDevice): void {
    const ref = this.modals.open(DeviceUsers, { size: 'xl', scrollable: true });
    ref.componentInstance.deviceId = d.id;
  }

  /** NextIT Bridge does not poll Pull devices yet; Push makes the device call Bridge itself. */
  protected usePush(d: VirtualDevice): void {
    this.store.patch(d.id, { protocol: 'Push' });
  }

  protected bufferPercent(d: VirtualDevice): number {
    return d.bufferCapacity ? Math.round((d.bufferUsed / d.bufferCapacity) * 100) : 0;
  }

  protected add(): void {
    this.modals.open(DeviceForm, { size: 'lg', backdrop: 'static' });
  }

  protected edit(device: VirtualDevice): void {
    const ref = this.modals.open(DeviceForm, { size: 'lg', backdrop: 'static' });
    ref.componentInstance.device = device;
  }

  protected remove(device: VirtualDevice): void {
    const ref = this.modals.open(ConfirmDelete);
    ref.componentInstance.name = device.name;
    ref.componentInstance.serial = device.serialNumber;
    ref.result.then(
      (ok) => ok && this.store.remove(device.id),
      () => undefined
    );
  }
}
