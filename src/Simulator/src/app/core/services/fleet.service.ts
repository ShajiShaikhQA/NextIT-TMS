import { Injectable, inject } from '@angular/core';
import { REBOOT_SECONDS, VirtualDevice, isBufferFull } from '../models/device';
import { ActivityLog } from './activity-log.service';
import { AttendanceService } from './attendance.service';
import { DeviceStore } from './device-store.service';
import { t } from 'src/app/core/i18n/i18n';

/**
 * Fleet Control: power, network, clock and buffer operations on virtual devices,
 * plus a 1-second engine that finishes reboots and sends heartbeats.
 */
@Injectable({ providedIn: 'root' })
export class FleetService {
  private readonly store = inject(DeviceStore);
  private readonly log = inject(ActivityLog);
  private readonly attendance = inject(AttendanceService);
  private timer?: ReturnType<typeof setInterval>;

  /** Start the background engine (called once at app start). */
  start(): void {
    if (this.timer) return;
    this.tick();
    this.timer = setInterval(() => this.tick(), 1000);
  }

  // ---------- power ----------

  powerOn(d: VirtualDevice): void {
    if (d.status !== 'Stopped') return;
    this.store.patch(d.id, { status: 'Running', lastHeartbeatAt: new Date().toISOString() });
    this.log.add(t('Device started'), 'success', d);
  }

  powerOff(d: VirtualDevice): void {
    if (d.status === 'Stopped') return;
    this.store.patch(d.id, { status: 'Stopped', rebootUntil: undefined });
    this.log.add(t('Device stopped'), 'info', d);
  }

  reboot(d: VirtualDevice): void {
    if (d.status === 'Stopped') return;
    const until = new Date(Date.now() + REBOOT_SECONDS * 1000).toISOString();
    this.store.patch(d.id, { status: 'Rebooting', rebootUntil: until });
    this.log.add(t('Reboot started ({seconds}s)', { seconds: REBOOT_SECONDS }), 'warning', d);
  }

  // ---------- network ----------

  toggleNetwork(d: VirtualDevice): void {
    if (d.network === 'Connected') {
      this.store.patch(d.id, { network: 'Lost' });
      this.log.add(t('Network lost — logs will queue in the device buffer'), 'danger', d);
    } else {
      this.store.patch(d.id, { network: 'Connected', lastHeartbeatAt: d.status === 'Running' ? new Date().toISOString() : d.lastHeartbeatAt });
      this.log.add(t('Network restored'), 'success', d);
    }
  }

  // ---------- clock ----------

  adjustClock(d: VirtualDevice, seconds: number): void {
    const offset = Math.max(-86400, Math.min(86400, d.clockOffsetSeconds + seconds));
    this.store.patch(d.id, { clockOffsetSeconds: offset });
    this.log.add(`Clock drift set to ${offset > 0 ? '+' : ''}${offset}s`, offset === 0 ? 'info' : 'warning', d);
  }

  resetClock(d: VirtualDevice): void {
    if (d.clockOffsetSeconds === 0) return;
    this.store.patch(d.id, { clockOffsetSeconds: 0 });
    this.log.add(t('Clock synced (drift 0s)'), 'success', d);
  }

  // ---------- buffer ----------

  fillBuffer(d: VirtualDevice): void {
    this.store.patch(d.id, { bufferUsed: d.bufferCapacity });
    this.log.add(t('Log buffer full — device will stop accepting punches'), 'danger', d);
  }

  clearBuffer(d: VirtualDevice): void {
    this.store.patch(d.id, { bufferUsed: 0 });
    this.attendance.clearDevice(d.id);
    this.log.add(t('Attendance logs deleted on the device'), 'info', d);
  }

  // ---------- bulk ----------

  powerOnMany(ids: string[]): void {
    this.byIds(ids).forEach((d) => this.powerOn(d));
  }

  powerOffMany(ids: string[]): void {
    this.byIds(ids).forEach((d) => this.powerOff(d));
  }

  rebootMany(ids: string[]): void {
    this.byIds(ids).forEach((d) => this.reboot(d));
  }

  // ---------- engine ----------

  private tick(): void {
    const now = Date.now();
    const nowIso = new Date(now).toISOString();
    const changes = new Map<string, Partial<VirtualDevice>>();
    for (const d of this.store.devices()) {
      if (d.status === 'Rebooting' && d.rebootUntil && Date.parse(d.rebootUntil) <= now) {
        changes.set(d.id, { status: 'Running', rebootUntil: undefined, lastHeartbeatAt: nowIso });
        this.log.add(t('Reboot finished — device running'), 'success', d);
      }
      // Heartbeats are real requests now: see PushService (Push devices). Pull devices are polled by the middleware.
    }
    this.store.patchMany(changes);
  }

  private byIds(ids: string[]): VirtualDevice[] {
    const set = new Set(ids);
    return this.store.devices().filter((d) => set.has(d.id));
  }

  /** Exposed for templates. */
  readonly isBufferFull = isBufferFull;
}
