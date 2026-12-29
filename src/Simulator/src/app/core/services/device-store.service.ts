import { Injectable, computed, inject, signal } from '@angular/core';
import { DEVICE_MODELS, DeviceInput, DeviceUser, VirtualDevice, deviceState, isBufferFull } from '../models/device';
import { ActivityLog } from './activity-log.service';
import { SimApi } from './sim-api.service';
import { t } from 'src/app/core/i18n/i18n';


/**
 * Holds all virtual devices and keeps them in the NextIT Bridge database (SIM_Devices),
 * so they survive a page refresh. One store per browser.
 */
@Injectable({ providedIn: 'root' })
export class DeviceStore {
  private readonly log = inject(ActivityLog);
  private readonly api = inject(SimApi);
  private readonly _devices = signal<VirtualDevice[]>(this.load());

  readonly devices = this._devices.asReadonly();
  readonly count = computed(() => this._devices().length);
  readonly onlineCount = computed(() => this._devices().filter((d) => deviceState(d) === 'Online').length);
  readonly offlineCount = computed(() => this._devices().filter((d) => deviceState(d) === 'Offline').length);
  readonly stoppedCount = computed(() => this._devices().filter((d) => d.status === 'Stopped').length);
  readonly bufferFullCount = computed(() => this._devices().filter((d) => isBufferFull(d)).length);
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
      network: 'Connected',
      createdAt: now,
      updatedAt: now
    };
    this.save([...this._devices(), device]);
    this.log.add(t('Device added'), 'info', device);
    return device;
  }

  /** Create several devices in one go (one save, one log line). */
  createMany(inputs: DeviceInput[]): VirtualDevice[] {
    const now = new Date().toISOString();
    const created = inputs.map<VirtualDevice>((input) => ({
      ...this.clean(input),
      id: crypto.randomUUID(),
      bufferUsed: 0,
      status: 'Stopped',
      network: 'Connected',
      createdAt: now,
      updatedAt: now
    }));
    this.save([...this._devices(), ...created]);
    this.log.add(t('Bulk created {count} device(s)', { count: created.length }), 'info');
    return created;
  }

  update(id: string, input: DeviceInput): void {
    this.save(
      this._devices().map((d) => (d.id === id ? { ...d, ...this.clean(input), updatedAt: new Date().toISOString() } : d))
    );
    const d = this.getById(id);
    if (d) this.log.add(t('Device settings changed'), 'info', d);
  }

  /** Change runtime fields (status, network, buffer, clock …) without touching settings or the activity log. */
  patch(id: string, changes: Partial<VirtualDevice>): void {
    this.save(this._devices().map((d) => (d.id === id ? { ...d, ...changes } : d)));
  }

  /** Apply several runtime patches with a single save. */
  patchMany(changes: Map<string, Partial<VirtualDevice>>): void {
    if (changes.size === 0) return;
    this.save(this._devices().map((d) => (changes.has(d.id) ? { ...d, ...changes.get(d.id) } : d)));
  }

  /** Adds or replaces a user in the device's memory (by user ID). */
  setDeviceUser(id: string, user: DeviceUser): void {
    this.save(this._devices().map((d) => (d.id === id ? { ...d, users: [...(d.users ?? []).filter((u) => u.pin !== user.pin), user].sort((a, b) => a.pin.localeCompare(b.pin, undefined, { numeric: true })) } : d)));
  }

  removeDeviceUser(id: string, pin: string): void {
    this.save(this._devices().map((d) => (d.id === id ? { ...d, users: (d.users ?? []).filter((u) => u.pin !== pin) } : d)));
  }

  /** Marks users enrolled here as uploaded to the server. */
  markUsersUploaded(id: string, pins: string[]): void {
    this.save(this._devices().map((d) => (d.id === id ? { ...d, users: (d.users ?? []).map((u) => (pins.includes(u.pin) ? { ...u, uploaded: true } : u)) } : d)));
  }

  /** Users enrolled on the devices are sent to the server again (e.g. after moving from the test server to NextIT Bridge). */
  markEnrollmentsUnsent(): number {
    let n = 0;
    this.save(
      this._devices().map((d) => ({
        ...d,
        users: (d.users ?? []).map((u) => (u.source === 'device' && u.uploaded ? (n++, { ...u, uploaded: false }) : u))
      }))
    );
    return n;
  }

  remove(id: string): void {
    const d = this.getById(id);
    this.save(this._devices().filter((x) => x.id !== id));
    if (d) this.log.add(t('Device deleted'), 'warning', d);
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
      { ...base, serialNumber: this.generateSerial(), name: 'Server Room Door', location: 'HQ 2nd Floor', type: 'Access', direction: 'InOut', model: DEVICE_MODELS.Access[1], protocol: 'Push', ipAddress: '192.168.1.210' }
    ];
    this.createMany(samples);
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

  /** Fill in fields added in later versions so older saved devices still work. */
  private normalize(d: Partial<VirtualDevice>): VirtualDevice {
    const status = (d.status as string) === 'Offline' ? 'Running' : (d.status ?? 'Stopped');
    return {
      ...(d as VirtualDevice),
      status,
      network: d.network ?? ((d.status as string) === 'Offline' ? 'Lost' : 'Connected'),
      bufferUsed: d.bufferUsed ?? 0,
      clockOffsetSeconds: d.clockOffsetSeconds ?? 0,
      users: d.users ?? []
    };
  }

  private save(devices: VirtualDevice[]): void {
    this._devices.set(devices);
    this.api.save('devices', devices);
  }

  private load(): VirtualDevice[] {
    return this.api.initial<Partial<VirtualDevice>>('devices').map((d) => this.normalize(d));
  }
}
