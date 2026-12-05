import { Injectable, computed, inject, signal } from '@angular/core';

import { AttemptResult, AttendanceLog, Outcome, PUNCH_CODES, PunchState, VerifyAttempt, VerifyMode, autoState } from '../models/attendance';
import { VirtualDevice, isBufferFull } from '../models/device';
import { deviceTimestamp } from '../models/device-clock';
import { enrolledFactors } from '../models/user';
import { AccessService } from './access.service';
import { ActivityLog } from './activity-log.service';
import { DeviceStore } from './device-store.service';
import { StorageHealth } from './storage-health.service';
import { UserStore } from './user-store.service';

const STORAGE_KEY = 'nextit.simulator.attempts.v1';
/** Attempts kept in the browser. The device buffer counter itself is not capped. */
const MAX_ATTEMPTS = 5000;

export interface PunchRequest {
  device: VirtualDevice;
  userId: string;
  mode: VerifyMode;
  outcome: Outcome;
  /** 'Auto' picks the state from the device clock (AUTO_STATE_RULES). Access devices use their direction. */
  punchState: PunchState | 'Auto';
  /** Device time to stamp on the record ("YYYY-MM-DD HH:mm:ss"); scenarios use it to replay a day. Default: device clock now. */
  at?: string;
  /** Who triggered it, for the attempts list. */
  source?: 'console' | 'scenario';
  /** Access devices: which reader (default from device direction / punch state), door number, duress. */
  reader?: 'In' | 'Out';
  doorNumber?: number;
  duress?: boolean;
}

/**
 * Runs a verification on a virtual device, the way the terminal would:
 * device must be on and have buffer space, the user must be enrolled for the chosen factors,
 * and a successful match writes an attendance log into the device buffer.
 */
@Injectable({ providedIn: 'root' })
export class AttendanceService {
  private readonly devices = inject(DeviceStore);
  private readonly users = inject(UserStore);
  private readonly activity = inject(ActivityLog);
  private readonly access = inject(AccessService);
  private readonly storage = inject(StorageHealth);

  private readonly _attempts = signal<VerifyAttempt[]>(this.load());
  /** Newest first. */
  readonly attempts = this._attempts.asReadonly();

  readonly punchesToday = computed(() => {
    const today = new Date().toISOString().slice(0, 10);
    return this._attempts().filter((a) => a.log && a.realTime.slice(0, 10) === today).length;
  });

  punch(req: PunchRequest): VerifyAttempt {
    // Always read the latest device state.
    const device = this.devices.getById(req.device.id) ?? req.device;
    const user = this.users.findByUserId(req.userId);
    const deviceTime = req.at ?? this.deviceTime(device);

    let result: AttemptResult = this.decide(device, req, user);
    let reader: 'In' | 'Out' | undefined;
    let doorName: string | undefined;
    if (device.type === 'Access' && user) {
      reader = this.readerFor(device, req);
      if (result === 'Match') {
        const decision = this.access.decide(device, user, deviceTime, reader, req.doorNumber, req.duress);
        doorName = decision.door?.name;
        if (!decision.granted) result = decision.denial!;
      }
    }
    const attempt: VerifyAttempt = {
      id: crypto.randomUUID(),
      deviceId: device.id,
      deviceName: device.name,
      serialNumber: device.serialNumber,
      userId: req.userId.trim(),
      userName: user?.name ?? '',
      mode: req.mode.label,
      result,
      deviceTime,
      realTime: new Date().toISOString(),
      // The terminal camera "captures" the employee: the photo is looked up from the employee by user ID
      // (not copied into every attempt, which used to fill up browser storage).
      door: doorName,
      reader,
      duress: req.duress || undefined
    };

    if (result === 'Match') {
      const state = device.type === 'Access' ? (reader === 'Out' ? 'Check-Out' : 'Check-In') : this.resolveState(device, req.punchState, deviceTime);
      const log: AttendanceLog = {
        logId: this.nextLogId(device.id),
        userId: attempt.userId,
        deviceTime,
        punchState: state,
        punchCode: PUNCH_CODES[state],
        verifyCode: req.mode.code,
        sent: false
      };
      attempt.log = log;
      this.devices.patch(device.id, { bufferUsed: device.bufferUsed + 1 });
      if (device.bufferUsed + 1 >= device.bufferCapacity) {
        this.activity.add('Log buffer full — device will stop accepting punches', 'danger', device);
      }
    }

    this.save([attempt, ...this._attempts()].slice(0, MAX_ATTEMPTS));
    return attempt;
  }

  /** Logs still waiting in a device buffer, oldest first. */
  pendingLogs(deviceId: string): VerifyAttempt[] {
    return this._attempts()
      .filter((a) => a.deviceId === deviceId && a.log && !a.log.sent)
      .reverse();
  }

  /**
   * The middleware acknowledged these logs: mark them sent.
   * Like a real terminal, the records stay in the device log memory (they still count toward
   * the buffer) until the logs are cleared on the device.
   */
  markSent(deviceId: string, logIds: number[]): void {
    const ids = new Set(logIds);
    this.save(
      this._attempts().map((a) =>
        a.deviceId === deviceId && a.log && ids.has(a.log.logId) && !a.log.sent ? { ...a, log: { ...a.log, sent: true } } : a
      )
    );
  }

  /**
   * The server asked for the logs again (DATA QUERY ATTLOG): every record still stored on the device
   * is marked as not sent, so the next uploads resend them. Returns how many were reset.
   */
  markAllUnsent(deviceId: string): number {
    let reset = 0;
    this.save(
      this._attempts().map((a) => {
        if (a.deviceId !== deviceId || !a.log || !a.log.sent) return a;
        reset++;
        return { ...a, log: { ...a.log, sent: false } };
      })
    );
    return reset;
  }

  /** Records on the device not yet acknowledged by the middleware. */
  queuedCount(deviceId: string): number {
    return this._attempts().filter((a) => a.deviceId === deviceId && a.log && !a.log.sent).length;
  }

  /** Queued records across all devices. */
  readonly queuedTotal = computed(() => this._attempts().filter((a) => a.log && !a.log.sent).length);

  /** Remove stored logs of a device (used when its buffer is cleared). */
  clearDevice(deviceId: string): void {
    this.save(this._attempts().filter((a) => a.deviceId !== deviceId));
  }

  clearAll(): void {
    this.save([]);
  }

  /** "YYYY-MM-DD HH:mm:ss" on the device clock: real time + drift, in the device's time zone. */
  deviceTime(d: Pick<VirtualDevice, 'timeZone' | 'clockOffsetSeconds'>, now = Date.now()): string {
    return deviceTimestamp(d, now);
  }

  private decide(device: VirtualDevice, req: PunchRequest, user: ReturnType<UserStore['findByUserId']>): AttemptResult {
    if (device.status !== 'Running') return 'Device Off';
    if (isBufferFull(device)) return 'Buffer Full';
    if (user && !user.active) return 'Inactive';
    if (req.outcome !== 'Auto') return req.outcome;

    if (!user) return 'Unknown User';
    const enrolled = enrolledFactors(user);
    if (!req.mode.factors.every((f) => enrolled.includes(f))) return 'Not Enrolled';
    if (user.validUntil && user.validUntil < (req.at ?? this.deviceTime(device)).slice(0, 10)) return 'Expired';
    return 'Match';
  }

  /** Reader side for an Access device: chosen, else from its direction, else from the punch state. */
  private readerFor(device: VirtualDevice, req: PunchRequest): 'In' | 'Out' {
    if (req.reader) return req.reader;
    if (device.direction === 'In' || device.direction === 'Out') return device.direction;
    return typeof req.punchState === 'string' && /Out$/.test(req.punchState) ? 'Out' : 'In';
  }

  private resolveState(device: VirtualDevice, chosen: PunchState | 'Auto', deviceTime: string): PunchState {
    if (device.type === 'Access') return device.direction === 'Out' ? 'Check-Out' : 'Check-In';
    return chosen === 'Auto' ? autoState(deviceTime.slice(11, 16)) : chosen;
  }

  private nextLogId(deviceId: string): number {
    const last = this._attempts().find((a) => a.deviceId === deviceId && a.log);
    return (last?.log?.logId ?? 0) + 1;
  }

  private persistTimer?: ReturnType<typeof setTimeout>;

  private save(attempts: VerifyAttempt[]): void {
    this._attempts.set(attempts);
    // Writing thousands of records on every punch is slow during load tests: write at most twice a second.
    clearTimeout(this.persistTimer);
    this.persistTimer = setTimeout(() => this.storage.write(STORAGE_KEY, this._attempts()), 500);
  }

  private load(): VerifyAttempt[] {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      // Older versions copied the photo into every attempt; drop those copies to free storage.
      return raw ? (JSON.parse(raw) as VerifyAttempt[]).map(({ photo: _photo, ...a }) => a as VerifyAttempt) : [];
    } catch {
      return [];
    }
  }
}
