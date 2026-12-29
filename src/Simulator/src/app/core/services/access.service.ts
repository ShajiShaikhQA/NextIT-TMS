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
import { t, t as translate } from 'src/app/core/i18n/i18n';

const MAX_EVENTS = 1000;

/** ZKTeco event codes for denials (what the device reports to NextIT Bridge). */
const DENIAL_CODE: Record<AccessDenial, number> = { 'No Access': 23, 'Outside Time Zone': 22, Holiday: 22, 'Anti-passback': 24, 'Door Locked': 21 };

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
    if (!door) return { granted: false, denial: 'No Access', note: t('Device has no door') };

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
      event: result.granted ? t('Access granted ({reader})', { reader: t(reader) }) : t('Access denied: {reason}', { reason: result.note }),
      granted: result.granted,
      alarm: result.denial === 'Anti-passback' ? 'Anti-passback' : undefined,
      code: result.granted ? 0 : DENIAL_CODE[result.denial ?? 'No Access'],
      direction: reader
    });
    if (result.granted && duress) {
      this.addEvent({ deviceTime, door, device, user, event: t('Duress verification — silent alarm'), granted: true, alarm: 'Duress', code: 103, direction: reader });
      this.activity.add(t('Duress alarm at {door} ({name})', { door: door.name, name: user.name }), 'danger', device);
    }
    return { ...result, door };
  }

  private evaluate(device: VirtualDevice, door: Door, user: SimUser, deviceTime: string, reader: 'In' | 'Out'): Omit<AccessDecision, 'door'> {
    if (door.mode === 'Emergency open') return { granted: true, note: t('Emergency open — free passage') };
    if (door.mode === 'Locked down') return { granted: false, denial: 'Door Locked', note: t('Door is locked down') };

    const s = this._state();
    // Doors of a device managed by NextIT Bridge follow only Bridge's authorizations for that device.
    const managed = (s.bridgeManaged ?? []).includes(device.id);
    const groups = s.groups
      .filter((g) => (managed ? g.source === 'bridge' && g.deviceId === device.id : g.source !== 'bridge'))
      .filter((g) => (g.allDoors || g.doorIds.includes(door.id)) && (g.allUsers || g.userIds.includes(user.userId)));
    if (groups.length === 0) return { granted: false, denial: 'No Access', note: t('Not in an access group for this door') };

    const date = deviceTime.slice(0, 10);
    const hhmm = deviceTime.slice(11, 16);
    const weekday = new Date(date + 'T00:00:00').getDay();
    const isHoliday = s.holidays.some((h) => h.date === date && (managed ? h.source === 'bridge' : h.source !== 'bridge'));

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
        ? { granted: false, denial: 'Holiday', note: t('Holiday — access not allowed') }
        : { granted: false, denial: 'Outside Time Zone', note: t('Outside allowed time ({day} {time})', { day: t(WEEKDAYS[weekday]), time: hhmm }) };
    }

    if (s.antiPassback.includes(device.id) && s.lastDirection[`${device.id}:${user.userId}`] === reader) {
      return { granted: false, denial: 'Anti-passback', note: `Anti-passback: already ${reader === 'In' ? 'inside' : 'outside'}` };
    }
    return { granted: true, note: 'Granted' };
  }

  // ---------- door operations ----------

  remoteOpen(door: Door): void {
    this.release(door, 'remote');
    this.addEvent({ door, event: t('Remote open'), code: 8 });
  }

  exitButton(door: Door): void {
    this.release(door, 'exit');
    this.addEvent({ door, event: t('Exit button pressed'), code: 202 });
  }

  /** Someone opens the door. Without a released lock this is a forced entry. */
  openDoor(door: Door): void {
    const d = this.door(door.id)!;
    const unlocked = d.mode === 'Emergency open' || (d.unlockedUntil && Date.parse(d.unlockedUntil) > Date.now());
    this.patchDoor(d.id, { sensor: 'Open', openedAt: new Date().toISOString() });
    if (unlocked) {
      this.addEvent({ door: d, event: t('Door opened'), code: 200 });
    } else {
      this.addEvent({ door: d, event: t('Door forced open'), alarm: 'Door forced open', code: 102 });
      this.activity.add(t('ALARM: {door} forced open', { door: d.name }), 'danger', this.devices.getById(d.deviceId));
    }
  }

  closeDoor(door: Door): void {
    this.patchDoor(door.id, { sensor: 'Closed', openedAt: undefined });
    this.addEvent({ door, event: t('Door closed'), code: 201 });
  }

  setMode(door: Door, mode: DoorMode): void {
    this.patchDoor(door.id, { mode, unlockedUntil: undefined });
    const alarm: AlarmKind | undefined = mode === 'Emergency open' ? 'Emergency open' : mode === 'Locked down' ? 'Lock down' : undefined;
    this.addEvent({ door, event: t('Door mode: {mode}', { mode: t(mode) }), alarm, code: mode === 'Emergency open' ? 205 : mode === 'Locked down' ? 9 : 7 });
  }

  setAllModes(mode: DoorMode): void {
    this._state().doors.forEach((d) => this.setMode(d, mode));
    this.activity.add(t('All doors set to {mode}', { mode: t(mode) }), mode === 'Normal' ? 'info' : 'danger');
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

  // ---------- NextIT Bridge ----------

  /** Door events of a device not sent to NextIT Bridge yet (oldest first). */
  pendingEvents(deviceId: string): AccessEvent[] {
    return this._state()
      .events.filter((e) => e.deviceId === deviceId && e.sent === false && e.code !== undefined)
      .reverse();
  }

  markEventsSent(ids: string[]): void {
    const set = new Set(ids);
    this.mutate((s) => ({ ...s, events: s.events.map((e) => (set.has(e.id) ? { ...e, sent: true } : e)) }));
  }

  isBridgeManaged(deviceId: string): boolean {
    return (this._state().bridgeManaged ?? []).includes(deviceId);
  }

  /**
   * Access commands from NextIT Bridge (ZKTeco Push, inBio / C3 style). Returns the ZKTeco result code (0 = done, -1 = not understood),
   * or null when the command is not an access command.
   *   DATA DELETE timezone|holiday|userauthorize *       DATA UPDATE timezone TimezoneId=…\tSunTime1=…
   *   DATA UPDATE holiday Holiday=yyyyMMdd               DATA UPDATE userauthorize Pin=…\tAuthorizeTimezoneId=…\tAuthorizeDoorId=<mask>
   *   SET OPTIONS AntiPassback=1,Door1Drivertime=5,…     SET OPTIONS Door1Mode=Normal|LockedDown|EmergencyOpen
   *   CONTROL DEVICE 1 <door> 1 <seconds>                (255 seconds = stay open)
   */
  applyBridgeCommand(device: VirtualDevice, text: string): number | null {
    const m = /^DATA\s+(UPDATE|DELETE)\s+(timezone|holiday|userauthorize)\b\s*(.*)$/i.exec(text);
    if (m) {
      this.manage(device.id);
      const [, op, table, rest] = m;
      const f = fields(rest);
      const t = table.toLowerCase();
      if (op.toUpperCase() === 'DELETE') {
        if (t === 'timezone') this.mutate((s) => ({ ...s, timeZones: s.timeZones.filter((z) => z.source !== 'bridge') }));
        else if (t === 'holiday') this.mutate((s) => ({ ...s, holidays: s.holidays.filter((h) => h.source !== 'bridge') }));
        else this.mutate((s) => ({ ...s, groups: s.groups.filter((g) => !(g.source === 'bridge' && g.deviceId === device.id)) }));
        return 0;
      }
      if (t === 'timezone') {
        const id = Number(f['TIMEZONEID']);
        if (!id) return -1;
        const tz: AccessTimeZone = {
          id: `bridge-tz-${id}`,
          name: translate('Time zone {id} (NextIT Bridge)', { id }),
          days: WEEKDAYS.map((d) => decodeWindow(Number(f[`${d.toUpperCase()}TIME1`] ?? 0))),
          holidaysApply: Number(f['HOL1TIME1'] ?? 0) === 0,
          source: 'bridge'
        };
        this.saveTimeZone(tz);
        return 0;
      }
      if (t === 'holiday') {
        const d = /^(\d{4})(\d{2})(\d{2})$/.exec(f['HOLIDAY'] ?? '');
        if (!d) return -1;
        const date = `${d[1]}-${d[2]}-${d[3]}`;
        this.mutate((s) =>
          s.holidays.some((h) => h.source === 'bridge' && h.date === date)
            ? s
            : { ...s, holidays: [...s.holidays, { id: crypto.randomUUID(), date, name: translate('Holiday (NextIT Bridge)'), source: 'bridge' as const }].sort((a, b) => a.date.localeCompare(b.date)) }
        );
        return 0;
      }
      // userauthorize: one Bridge group per (device, time zone, doors), listing its users.
      const pin = f['PIN'];
      const tz = Number(f['AUTHORIZETIMEZONEID']);
      const mask = Number(f['AUTHORIZEDOORID']);
      if (!pin || !tz || !mask) return -1;
      this.syncDoors();
      const doorIds = this._state().doors.filter((x) => x.deviceId === device.id && mask & (1 << (x.number - 1))).map((x) => x.id);
      const id = `bridge-${device.id}-${tz}-${mask}`;
      this.mutate((s) => {
        const g = s.groups.find((x) => x.id === id);
        const group: AccessGroup = g
          ? { ...g, userIds: g.userIds.includes(pin) ? g.userIds : [...g.userIds, pin] }
          : { id, name: `${device.name}: time zone ${tz}, doors ${doorNumbers(mask)}`, timeZoneId: `bridge-tz-${tz}`, allDoors: false, doorIds, allUsers: false, userIds: [pin], source: 'bridge', deviceId: device.id };
        return { ...s, groups: g ? s.groups.map((x) => (x.id === id ? group : x)) : [...s.groups, group] };
      });
      return 0;
    }

    const opt = /^SET\s+OPTIONS\s+(.*)$/i.exec(text);
    if (opt && /(AntiPassback|Door\d(Drivertime|Detectortime|Mode))\s*=/i.test(opt[1])) {
      this.syncDoors();
      for (const part of opt[1].split(/[,\t]/)) {
        const [k, v] = part.split('=').map((x) => x?.trim());
        if (!k || v === undefined) continue;
        if (/^AntiPassback$/i.test(k)) {
          this.manage(device.id);
          const on = v === '1';
          this.mutate((s) => ({ ...s, antiPassback: on ? [...new Set([...s.antiPassback, device.id])] : s.antiPassback.filter((x) => x !== device.id) }));
          continue;
        }
        const dm = /^Door(\d)(Drivertime|Detectortime|Mode)$/i.exec(k);
        const door = dm && this._state().doors.find((x) => x.deviceId === device.id && x.number === Number(dm[1]));
        if (!dm || !door) continue;
        const what = dm[2].toLowerCase();
        if (what === 'drivertime') this.patchDoor(door.id, { unlockSeconds: Math.max(1, Number(v) || door.unlockSeconds) });
        else if (what === 'detectortime') this.patchDoor(door.id, { heldOpenSeconds: Math.max(1, Number(v) || door.heldOpenSeconds) });
        else {
          const mode: DoorMode = /locked/i.test(v) ? 'Locked down' : /emergency/i.test(v) ? 'Emergency open' : 'Normal';
          if (door.mode !== mode) this.setMode(door, mode);
        }
      }
      return 0;
    }

    const ctl = /^CONTROL\s+DEVICE\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)/i.exec(text);
    if (ctl) {
      this.syncDoors();
      const door = this._state().doors.find((x) => x.deviceId === device.id && x.number === Number(ctl[2]));
      if (!door) return -1;
      if (Number(ctl[4]) === 255) this.setMode(door, 'Emergency open');
      else if (Number(ctl[3]) > 0) this.remoteOpen(door);
      return 0;
    }
    return null;
  }

  private manage(deviceId: string): void {
    if (!(this._state().bridgeManaged ?? []).includes(deviceId)) {
      this.mutate((s) => ({ ...s, bridgeManaged: [...(s.bridgeManaged ?? []), deviceId] }));
    }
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
          this.addEvent({ door: d, event: t('Door held open more than {seconds}s', { seconds: d.heldOpenSeconds }), alarm: 'Door held open', code: 28 });
          this.activity.add(t('ALARM: {door} held open', { door: d.name }), 'danger', this.devices.getById(d.deviceId));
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
    code: number;
    direction?: 'In' | 'Out';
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
      alarm: e.alarm,
      deviceId: e.door.deviceId,
      doorNumber: e.door.number,
      code: e.code,
      direction: e.direction,
      sent: false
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

/** "key=value" pairs separated by tabs (keys upper-cased). */
function fields(text: string): Record<string, string> {
  const f: Record<string, string> = {};
  for (const part of text.split('\t')) {
    const i = part.indexOf('=');
    if (i > 0) f[part.slice(0, i).trim().toUpperCase()] = part.slice(i + 1).trim();
  }
  return f;
}

/** ZKTeco packed window (HHmm from << 16 | HHmm to) → from/to; 0 = closed. */
function decodeWindow(v: number): { from: string; to: string } {
  if (!v) return { from: '', to: '' };
  const f = v >> 16;
  const t = v & 0xffff;
  const hm = (x: number) => `${String(Math.floor(x / 100)).padStart(2, '0')}:${String(x % 100).padStart(2, '0')}`;
  return { from: hm(f), to: hm(t) };
}

function doorNumbers(mask: number): string {
  return [1, 2, 3, 4].filter((n) => mask & (1 << (n - 1))).join(', ');
}
