import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { NgbModal } from '@ng-bootstrap/ng-bootstrap';

import { SharedModule } from 'src/app/theme/shared/shared.module';
import { STATE_BADGE, VirtualDevice, deviceState, isBufferFull } from 'src/app/core/models/device';
import { deviceClock } from 'src/app/core/models/device-clock';
import { timeAgo } from 'src/app/core/models/time-ago';
import { ActivityLog } from 'src/app/core/services/activity-log.service';
import { AttendanceService } from 'src/app/core/services/attendance.service';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { FleetService } from 'src/app/core/services/fleet.service';
import { BulkCreate } from './bulk-create/bulk-create';
import { DeviceDialog } from '../device-terminal/device-dialog';

@Component({
  selector: 'app-fleet',
  imports: [SharedModule],
  templateUrl: './fleet.html'
})
export class Fleet {
  protected readonly store = inject(DeviceStore);
  protected readonly fleet = inject(FleetService);
  protected readonly activity = inject(ActivityLog);
  protected readonly attendance = inject(AttendanceService);
  private readonly modals = inject(NgbModal);

  protected readonly stateBadge = STATE_BADGE;
  protected readonly state = deviceState;
  protected readonly bufferFull = isBufferFull;

  protected readonly now = signal(Date.now());
  protected readonly selected = signal<Set<string>>(new Set());
  protected readonly logLimit = signal(15);

  protected readonly selectedCount = computed(() => this.selected().size);
  protected readonly allSelected = computed(() => this.store.count() > 0 && this.selected().size === this.store.count());
  protected readonly recentActivity = computed(() => this.activity.entries().slice(0, this.logLimit()));

  constructor() {
    const timer = setInterval(() => this.now.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  // ---- display helpers ----
  protected clock(d: VirtualDevice): string {
    return deviceClock(d, this.now());
  }

  protected ago(iso?: string): string {
    return timeAgo(iso, this.now());
  }

  protected rebootLeft(d: VirtualDevice): number {
    return d.rebootUntil ? Math.max(0, Math.ceil((Date.parse(d.rebootUntil) - this.now()) / 1000)) : 0;
  }

  protected bufferPercent(d: VirtualDevice): number {
    return d.bufferCapacity ? Math.min(100, Math.round((d.bufferUsed / d.bufferCapacity) * 100)) : 0;
  }

  // ---- selection ----
  protected isSelected(id: string): boolean {
    return this.selected().has(id);
  }

  protected toggle(id: string): void {
    const next = new Set(this.selected());
    if (next.has(id)) next.delete(id);
    else next.add(id);
    this.selected.set(next);
  }

  protected toggleAll(): void {
    this.selected.set(this.allSelected() ? new Set() : new Set(this.store.devices().map((d) => d.id)));
  }

  // ---- bulk actions ----
  protected startSelected(): void {
    this.fleet.powerOnMany([...this.selected()]);
  }

  protected stopSelected(): void {
    this.fleet.powerOffMany([...this.selected()]);
  }

  protected rebootSelected(): void {
    this.fleet.rebootMany([...this.selected()]);
  }

  /** Open the device UI with all operations for one device. */
  protected openDevice(d: VirtualDevice): void {
    const ref = this.modals.open(DeviceDialog, { size: 'xl', centered: true, windowClass: 'neu-modal' });
    ref.componentInstance.deviceId = d.id;
  }

  protected bulkCreate(): void {
    this.modals.open(BulkCreate, { size: 'lg', backdrop: 'static' });
  }
}
