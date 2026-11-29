import { Injectable, computed, signal } from '@angular/core';
import { DEVICE_MODELS, DeviceInput, VirtualDevice } from '../models/device';

const STORAGE_KEY = 'nextit.simulator.devices.v1';

/**
 * Holds all virtual devices and keeps them in the browser's localStorage,
 * so they survive a page refresh. One store per browser.
 */
@Injectable({ providedIn: 'root' })
export class DeviceStore {
  private readonly _devices = signal<VirtualDevice[]>(this.load());

  readonly devices = this._devices.asReadonly();
  readonly count = computed(() => this._devices().length);
  readonly runningCount = computed(() => this._devices().filter((d) => d.status === 'Running').length);
  readonly bufferedLogs = computed(() => this._devices().reduce((sum, d) => sum + d.bufferUsed, 0));

  getById(id: string): VirtualDevice | undefined {
    return this._devices().find((d) => d.id === id);
  }

  /** True if another device (not `exceptId`) already uses this serial number. */
  isSerialTaken(serial: string, exceptId?: string): boolean {
    const s = serial.trim().toUpperCase();
    return this._devices().some((d) => d.serialNumber === s && d.id !== exceptId);
  }

  create(input: DeviceInput): VirtualDevice {
    const now = new Date().toISOString();
    const device: VirtualDevice = {
      ...this.clean(input),
      id: crypto.randomUUID(),
      bufferUsed: 0,
      status: 'Stopped',
      createdAt: now,
      updatedAt: now
    };
    this.save([...this._devices(), device]);
    return device;
  }

  update(id: string, input: DeviceInput): void {
    this.save(
      this._devices().map((d) => (d.id === id ? { ...d, ...this.clean(input), updatedAt: new Date().toISOString() } : d))
    );
  }

  remove(id: string): void {
    this.save(this._devices().filter((d) => d.id !== id));
  }

  /** Random ZKTeco-style serial, e.g. NXT7K2M9QW41, guaranteed unique in this store. */
  generateSerial(): string {
    const chars = 'ABCDEFGHJKLMNPQRSTUVWXYZ0123456789';
    let serial = '';
    do {
      serial = 'NXT' + Array.from({ length: 9 }, () => chars[Math.floor(Math.random() * chars.length)]).join('');
    } while (this.isSerialTaken(serial));
    return serial;
  }

  /** A few ready-made devices for a quick start. */
  addSamples(): void {
    const base = { firmware: 'Ver 6.60', timeZone: 'Asia/Qatar', clockOffsetSeconds: 0, bufferCapacity: 100000 };
    const samples: DeviceInput[] = [
      { ...base, serialNumber: this.generateSerial(), name: 'Main Gate - In', location: 'HQ Ground Floor', type: 'Attendance', direction: 'In', model: DEVICE_MODELS.Attendance[0], protocol: 'Push', ipAddress: '192.168.1.201' },
      { ...base, serialNumber: this.generateSerial(), name: 'Main Gate - Out', location: 'HQ Ground Floor', type: 'Attendance', direction: 'Out', model: DEVICE_MODELS.Attendance[0], protocol: 'Push', ipAddress: '192.168.1.202' },
      { ...base, serialNumber: this.generateSerial(), name: 'Server Room Door', location: 'HQ 2nd Floor', type: 'Access', direction: 'InOut', model: DEVICE_MODELS.Access[1], protocol: 'Pull', ipAddress: '192.168.1.210' }
    ];
    samples.forEach((s) => this.create(s));
  }

  private clean(input: DeviceInput): DeviceInput {
    return {
      ...input,
      serialNumber: input.serialNumber.trim().toUpperCase(),
      name: input.name.trim(),
      location: input.location.trim(),
      ipAddress: input.ipAddress.trim(),
      firmware: input.firmware.trim(),
      clockOffsetSeconds: Number(input.clockOffsetSeconds) || 0,
      bufferCapacity: Number(input.bufferCapacity)
    };
  }

  private save(devices: VirtualDevice[]): void {
    this._devices.set(devices);
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(devices));
    } catch {
      // Storage full or blocked: keep working in memory.
    }
  }

  private load(): VirtualDevice[] {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      return raw ? (JSON.parse(raw) as VirtualDevice[]) : [];
    } catch {
      return [];
    }
  }
}
