import { Injectable, computed, inject, signal } from '@angular/core';

import {
  AccessEvent,
  AccessGroup,
  AccessState,
  AccessTimeZone,
  AlarmKind,
  DEFAULT_GROUPS,
  DEFAULT_TIME_ZONES,
  Door,
  DoorMode,
  Holiday,
  WEEKDAYS,
  doorCount
} from '../models/access';
import { VirtualDevice } from '../models/device';
import { SimUser } from '../models/user';
import { deviceTimestamp } from '../models/device-clock';
import { ActivityLog } from './activity-log.service';
import { SimApi } from './sim-api.service';
import { DeviceStore } from './device-store.service';

const MAX_EVENTS = 1000;

export type AccessDenial = 'No Access' | 'Outside Time Zone' | 'Holiday' | 'Anti-passback' | 'Door Locked';

export interface AccessDecision {
  granted: boolean;
  denial?: AccessDenial;
  door?: Door;
  note: string;
}

/**
 * Access control for Access-type devices: doors, access groups, time zones, holidays,
 * anti-passback, door modes, and door alarms (forced, held open, duress).
 */
@Injectable({ providedIn: 'root' })
export class AccessService {
  private readonly devices = inject(DeviceStore);
  private readonly activity = inject(ActivityLog);

  private readonly api = inject(SimApi);
  private readonly _state = signal<AccessState>(this.load());
  readonly state = this._state.asReadonly();
  readonly doors = computed(() => this._state().doors);
  readonly activeAlarms = computed(() => this._state().events.filter((e) => e.alarm && !e.acknowledged));

  private timer?: ReturnType<typeof setInterval>;

  start(): void {
    if (this.timer) return;
    this.syncDoors();
    this.timer = setInterval(() => this.tick(), 1000);
  }

  // ---------- decisions (called by AttendanceService for Access devices) ----------

  decide(device: VirtualDevice, user: SimUser, deviceTime: string, reader: 'In' | 'Out', doorNumber = 1, duress = false): AccessDecision {
    this.syncDoors();
    const door = this._state().doors.find((d) => d.deviceId === device.id && d.number === doorNumber) ?? this._state().doors.find((d) => d.deviceId === device.id);
    if (!door) return { granted: false, denial: 'No Access', note: 'Device has no door' };

    const result = this.evaluate(device, door, user, deviceTime, reader);
    const key = `${device.id}:${user.userId}`;
    if (result.granted) {
      this.mutate((s) => ({ ...s, lastDirection: { ...s.lastDirection, [key]: reader } }));
      this.release(door, 'granted');
    }
    this.addEvent({
      deviceTime,
      door,
      device,
      user,
      event: result.granted ? `Access granted (${reader})` : `Access denied: ${result.note}`,
      granted: result.granted,
      alarm: result.denial === 'Anti-passback' ? 'Anti-passback' : undefined
    });
    if (result.granted && duress) {
      this.addEvent({ deviceTime, door, device, user, event: 'Duress verification — silent alarm', granted: true, alarm: 'Duress' });
      this.activity.add(`Duress alarm at ${door.name} (${user.name})`, 'danger', device);
    }
    return { ...result, door };
  }

  private evaluate(device: VirtualDevice, door: Door, user: SimUser, deviceTime: string, reader: 'In' | 'Out'): Omit<AccessDecision, 'door'> {
    if (door.mode === 'Emergency open') return { granted: true, note: 'Emergency open — free passage' };
    if (door.mode === 'Locked down') return { granted: false, denial: 'Door Locked', note: 'Door is locked down' };

    const s = this._state();
    const groups = s.groups.filter((g) => (g.allDoors || g.doorIds.includes(door.id)) && (g.allUsers || g.userIds.includes(user.userId)));
    if (groups.length === 0) return { granted: false, denial: 'No Access', note: 'Not in an access group for this door' };

    const date = deviceTime.slice(0, 10);
    const hhmm = deviceTime.slice(11, 16);
    const weekday = new Date(date + 'T00:00:00').getDay();
    const isHoliday = s.holidays.some((h) => h.date === date);

    let holidayBlocked = false;
    const inTime = groups.some((g) => {
      const tz = s.timeZones.find((t) => t.id === g.timeZoneId);
      if (!tz) return false;
      if (isHoliday && tz.holidaysApply) {
        holidayBlocked = true;
        return false;
      }
      const day = tz.days[weekday];
      return !!day.from && !!day.to && hhmm >= day.from && hhmm <= day.to;
    });
    if (!inTime) {
      return holidayBlocked
        ? { granted: false, denial: 'Holiday', note: 'Holiday — access not allowed' }
        : { granted: false, denial: 'Outside Time Zone', note: `Outside allowed time (${WEEKDAYS[weekday]} ${hhmm})` };
    }

    if (s.antiPassback.includes(device.id) && s.lastDirection[`${device.id}:${user.userId}`] === reader) {
      return { granted: false, denial: 'Anti-passback', note: `Anti-passback: already ${reader === 'In' ? 'inside' : 'outside'}` };
    }
    return { granted: true, note: 'Granted' };
  }

  // ---------- door operations ----------

  remoteOpen(door: Door): void {
    this.release(door, 'remote');
    this.addEvent({ door, event: 'Remote open' });
  }

  exitButton(door: Door): void {
    this.release(door, 'exit');
    this.addEvent({ door, event: 'Exit button pressed' });
  }

  /** Someone opens the door. Without a released lock this is a forced entry. */
  openDoor(door: Door): void {
    const d = this.door(door.id)!;
    const unlocked = d.mode === 'Emergency open' || (d.unlockedUntil && Date.parse(d.unlockedUntil) > Date.now());
    this.patchDoor(d.id, { sensor: 'Open', openedAt: new Date().toISOString() });
    if (unlocked) {
      this.addEvent({ door: d, event: 'Door opened' });
    } else {
      this.addEvent({ door: d, event: 'Door forced open', alarm: 'Door forced open' });
      this.activity.add(`ALARM: ${d.name} forced open`, 'danger', this.devices.getById(d.deviceId));
    }
  }

  closeDoor(door: Door): void {
    this.patchDoor(door.id, { sensor: 'Closed', openedAt: undefined });
    this.addEvent({ door, event: 'Door closed' });
  }

  setMode(door: Door, mode: DoorMode): void {
    this.patchDoor(door.id, { mode, unlockedUntil: undefined });
    const alarm: AlarmKind | undefined = mode === 'Emergency open' ? 'Emergency open' : mode === 'Locked down' ? 'Lock down' : undefined;
    this.addEvent({ door, event: `Door mode: ${mode}`, alarm });
  }

  setAllModes(mode: DoorMode): void {
    this._state().doors.forEach((d) => this.setMode(d, mode));
    this.activity.add(`All doors set to ${mode}`, mode === 'Normal' ? 'info' : 'danger');
  }

  toggleAntiPassback(device: VirtualDevice): void {
    const on = this._state().antiPassback.includes(device.id);
    this.mutate((s) => ({
      ...s,
      antiPassback: on ? s.antiPassback.filter((x) => x !== device.id) : [...s.antiPassback, device.id]
    }));
    this.activity.add(`Anti-passback ${on ? 'off' : 'on'}`, 'info', device);
  }

  isAntiPassback(deviceId: string): boolean {
    return this._state().antiPassback.includes(deviceId);
  }

  acknowledge(id: string): void {
    this.mutate((s) => ({ ...s, events: s.events.map((e) => (e.id === id ? { ...e, acknowledged: true } : e)) }));
  }

  acknowledgeAll(): void {
    this.mutate((s) => ({ ...s, events: s.events.map((e) => (e.alarm ? { ...e, acknowledged: true } : e)) }));
  }

  clearEvents(): void {
    this.mutate((s) => ({ ...s, events: [] }));
  }

  // ---------- configuration ----------

  saveGroup(g: AccessGroup): void {
    this.mutate((s) => ({ ...s, groups: s.groups.some((x) => x.id === g.id) ? s.groups.map((x) => (x.id === g.id ? g : x)) : [...s.groups, g] }));
  }

  removeGroup(id: string): void {
    this.mutate((s) => ({ ...s, groups: s.groups.filter((g) => g.id !== id) }));
  }

  saveTimeZone(tz: AccessTimeZone): void {
    this.mutate((s) => ({
      ...s,
      timeZones: s.timeZones.some((x) => x.id === tz.id) ? s.timeZones.map((x) => (x.id === tz.id ? tz : x)) : [...s.timeZones, tz]
    }));
  }

  removeTimeZone(id: string): boolean {
    if (this._state().groups.some((g) => g.timeZoneId === id)) return false;
    this.mutate((s) => ({ ...s, timeZones: s.timeZones.filter((t) => t.id !== id) }));
    return true;
  }

  addHoliday(h: Omit<Holiday, 'id'>): void {
    this.mutate((s) => ({ ...s, holidays: [...s.holidays, { ...h, id: crypto.randomUUID() }].sort((a, b) => a.date.localeCompare(b.date)) }));
  }

  removeHoliday(id: string): void {
    this.mutate((s) => ({ ...s, holidays: s.holidays.filter((h) => h.id !== id) }));
  }

  /** Rename a door; an empty name goes back to the device's name. */
  renameDoor(door: Door, name: string): void {
    const n = name.trim();
    if (!n) {
      this.patchDoor(door.id, { customName: false });
      this.syncDoors();
    } else this.patchDoor(door.id, { name: n, customName: true });
  }

  /**
   * The Devices list is the only source: one door per channel for every Access device. Doors of deleted devices
   * (or devices that are no longer Access type) go, and so do their places in access groups and anti-passback.
   * Door names follow the device name unless someone renamed the door.
   */
  syncDoors(): void {
    const access = this.devices.devices().filter((d) => d.type === 'Access');
    const doors = this._state().doors;
    const autoName = (a: VirtualDevice, n: number) => (doorCount(a.model) === 1 ? a.name : `${a.name} – Door ${n}`);
    const keep = doors
      .filter((d) => access.some((a) => a.id === d.deviceId && d.number <= doorCount(a.model)))
      .map((d) => {
        const a = access.find((x) => x.id === d.deviceId)!;
        return d.customName || d.name === autoName(a, d.number) ? d : { ...d, name: autoName(a, d.number) };
      });
    const renamed = keep.some((d) => !doors.includes(d));
    const add: Door[] = [];
    for (const a of access) {
      for (let n = 1; n <= doorCount(a.model); n++) {
        if (!keep.some((d) => d.deviceId === a.id && d.number === n)) {
          add.push({
            id: crypto.randomUUID(),
            deviceId: a.id,
            number: n,
            name: autoName(a, n),
            mode: 'Normal',
            unlockSeconds: 5,
            heldOpenSeconds: 15,
            sensor: 'Closed'
          });
        }
      }
    }
    const ids = new Set(access.map((a) => a.id));
    const s = this._state();
    const staleApb = s.antiPassback.some((id) => !ids.has(id));
    if (add.length || keep.length !== doors.length || renamed || staleApb) {
      const doorIds = new Set([...keep, ...add].map((d) => d.id));
      this.mutate((st) => ({
        ...st,
        doors: [...keep, ...add],
        groups: st.groups.map((g) => ({ ...g, doorIds: g.doorIds.filter((id) => doorIds.has(id)) })),
        antiPassback: st.antiPassback.filter((id) => ids.has(id)),
        lastDirection: Object.fromEntries(Object.entries(st.lastDirection).filter(([k]) => ids.has(k.split(':')[0])))
      }));
    }
  }

  // ---------- engine ----------

  private tick(): void {
    this.syncDoors();
    const now = Date.now();
    for (const d of this._state().doors) {
      if (d.unlockedUntil && Date.parse(d.unlockedUntil) <= now) {
        this.patchDoor(d.id, { unlockedUntil: undefined });
      }
      if (d.sensor === 'Open' && d.openedAt && d.mode !== 'Emergency open' && now - Date.parse(d.openedAt) > d.heldOpenSeconds * 1000) {
        const already = this._state().events.some((e) => e.doorId === d.id && e.alarm === 'Door held open' && e.at >= d.openedAt!);
        if (!already) {
          this.addEvent({ door: d, event: `Door held open more than ${d.heldOpenSeconds}s`, alarm: 'Door held open' });
          this.activity.add(`ALARM: ${d.name} held open`, 'danger', this.devices.getById(d.deviceId));
        }
      }
    }
  }

  /** Release the lock; for a granted access, the person walks through (open, then close). */
  private release(door: Door, why: 'granted' | 'remote' | 'exit'): void {
    const d = this.door(door.id)!;
    this.patchDoor(d.id, { unlockedUntil: new Date(Date.now() + d.unlockSeconds * 1000).toISOString() });
    if (why === 'granted' && d.sensor === 'Closed') {
      setTimeout(() => this.patchDoor(d.id, { sensor: 'Open', openedAt: new Date().toISOString() }), 800);
      setTimeout(() => this.patchDoor(d.id, { sensor: 'Closed', openedAt: undefined }), 3500);
    }
  }

  private door(id: string): Door | undefined {
    return this._state().doors.find((d) => d.id === id);
  }

  private patchDoor(id: string, changes: Partial<Door>): void {
    this.mutate((s) => ({ ...s, doors: s.doors.map((d) => (d.id === id ? { ...d, ...changes } : d)) }));
  }

  private addEvent(e: {
    door: Door;
    event: string;
    deviceTime?: string;
    device?: VirtualDevice;
    user?: SimUser;
    granted?: boolean;
    alarm?: AlarmKind;
  }): void {
    const device = e.device ?? this.devices.getById(e.door.deviceId);
    const ev: AccessEvent = {
      id: crypto.randomUUID(),
      at: new Date().toISOString(),
      deviceTime: e.deviceTime ?? (device ? deviceTimestamp(device) : new Date().toISOString().replace('T', ' ').slice(0, 19)),
      doorId: e.door.id,
      doorName: e.door.name,
      deviceName: device?.name ?? '',
      userId: e.user?.userId,
      userName: e.user?.name,
      event: e.event,
      granted: e.granted,
      alarm: e.alarm
    };
    this.mutate((s) => ({ ...s, events: [ev, ...s.events].slice(0, MAX_EVENTS) }));
  }

  private mutate(fn: (s: AccessState) => AccessState): void {
    this._state.set(fn(this._state()));
    this.api.saveSetting('access', this._state());
  }

  private load(): AccessState {
    const year = new Date().getFullYear();
    const defaults: AccessState = {
      timeZones: DEFAULT_TIME_ZONES,
      holidays: [{ id: 'hol-nd', date: `${year}-12-18`, name: 'Qatar National Day' }],
      groups: DEFAULT_GROUPS,
      doors: [],
      antiPassback: [],
      lastDirection: {},
      events: []
    };
    try {
      const stored = this.api.setting<Partial<AccessState>>('access');
      if (!stored) return defaults;
      const saved = { ...defaults, ...stored } as AccessState;
      // Lock releases and open-door timers do not survive a page reload: start with doors closed and locked.
      saved.doors = saved.doors.map((d) => ({ ...d, sensor: 'Closed', openedAt: undefined, unlockedUntil: undefined }));
      return saved;
    } catch {
      return defaults;
    }
  }
}
