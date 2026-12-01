import { Component, DestroyRef, OnInit, computed, inject, input, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';

import {
  AUTO_STATE_RULES,
  AttemptResult,
  OUTCOMES,
  Outcome,
  PUNCH_STATES,
  PunchState,
  VERIFY_MODES,
  VerifyAttempt,
  autoState
} from 'src/app/core/models/attendance';
import { VirtualDevice, deviceState, isBufferFull } from 'src/app/core/models/device';
import { Factor, SimUser, enrolledFactors } from 'src/app/core/models/user';
import { timeAgo } from 'src/app/core/models/time-ago';
import { AccessService } from 'src/app/core/services/access.service';
import { AttendanceService } from 'src/app/core/services/attendance.service';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { FleetService } from 'src/app/core/services/fleet.service';
import { PushService } from 'src/app/core/services/push.service';
import { UserStore } from 'src/app/core/services/user-store.service';

/** What the device screen says for each result. */
const SCREEN: Record<AttemptResult, { title: string; detail: string; ok: boolean }> = {
  Match: { title: 'Thank you', detail: '', ok: true },
  'No Match': { title: 'Please try again', detail: 'Verification failed', ok: false },
  'Low Quality': { title: 'Please try again', detail: 'Low quality — present again', ok: false },
  Spoof: { title: 'Access denied', detail: 'Fake / spoof detected', ok: false },
  'Not Enrolled': { title: 'Not enrolled', detail: 'No template for this method', ok: false },
  Expired: { title: 'Access denied', detail: 'User validity expired', ok: false },
  'Unknown User': { title: 'Not registered', detail: 'User ID not found', ok: false },
  Inactive: { title: 'Not activated', detail: 'Employee is not active', ok: false },
  'Device Off': { title: 'No response', detail: 'Device is off', ok: false },
  'Buffer Full': { title: 'Log full', detail: 'Attendance log is full', ok: false },
  'No Access': { title: 'Access denied', detail: 'No access to this door', ok: false },
  'Outside Time Zone': { title: 'Access denied', detail: 'Outside allowed time', ok: false },
  Holiday: { title: 'Access denied', detail: 'Holiday', ok: false },
  'Anti-passback': { title: 'Access denied', detail: 'Anti-passback', ok: false },
  'Door Locked': { title: 'Door locked', detail: 'Lock-down mode', ok: false }
};

interface Sensor {
  factor: Factor;
  label: string;
  icon: string;
}

const SENSORS: Sensor[] = [
  { factor: 'Fingerprint', label: 'Finger', icon: 'icon-target' },
  { factor: 'Face', label: 'Face', icon: 'icon-aperture' },
  { factor: 'Card', label: 'Card', icon: 'icon-credit-card' },
  { factor: 'Palm', label: 'Palm', icon: 'icon-pause-circle' },
  { factor: 'Iris', label: 'Iris', icon: 'icon-eye' }
];

const STATE_KEYS: { state: PunchState; short: string; icon: string }[] = [
  { state: 'Check-In', short: 'Check In', icon: 'icon-log-in' },
  { state: 'Check-Out', short: 'Check Out', icon: 'icon-log-out' },
  { state: 'Break-Out', short: 'Break Out', icon: 'icon-pause' },
  { state: 'Break-In', short: 'Break In', icon: 'icon-corner-down-left' },
  { state: 'OT-In', short: 'OT In', icon: 'icon-plus-circle' },
  { state: 'OT-Out', short: 'OT Out', icon: 'icon-minus-circle' }
];

/**
 * A virtual terminal drawn like the real device (neumorphic style): screen, state keys,
 * sensors (finger, face, card, palm, iris), keypad for user ID / PIN. With `admin` on, it also
 * shows the device operations from Fleet Control (power, reboot, network, clock, log buffer).
 */
@Component({
  selector: 'app-device-terminal',
  imports: [FormsModule, DecimalPipe],
  templateUrl: './device-terminal.html',
  styleUrl: './device-terminal.scss'
})
export class DeviceTerminal implements OnInit {
  private readonly devices = inject(DeviceStore);
  protected readonly users = inject(UserStore);
  private readonly attendance = inject(AttendanceService);
  private readonly access = inject(AccessService);
  protected readonly fleet = inject(FleetService);
  private readonly push = inject(PushService);

  /** Device to show. */
  readonly deviceId = input.required<string>();
  /** Show the device operations panel (Fleet Control popup). */
  readonly admin = input(false);

  protected readonly sensors = SENSORS;
  protected readonly stateKeys = STATE_KEYS;
  protected readonly outcomes = OUTCOMES;
  protected readonly combos = VERIFY_MODES.filter((m) => m.factors.length > 1);
  protected readonly autoRules = AUTO_STATE_RULES;

  // ---- what the tester sets ----
  /** Who stands in front of the device (identified by finger / face / card / palm / iris). */
  protected readonly personId = signal('');
  protected readonly outcome = signal<Outcome>('Auto');
  /** '' = single factor (the sensor pressed); otherwise a combined verify mode key. */
  protected readonly combo = signal('');
  protected readonly chosenState = signal<PunchState | null>(null);
  protected readonly reader = signal<'In' | 'Out'>('In');
  protected readonly doorNumber = signal(1);
  protected readonly duress = signal(false);

  // ---- device screen ----
  protected readonly now = signal(Date.now());
  /** Digits typed on the keypad. */
  protected readonly entry = signal('');
  protected readonly last = signal<VerifyAttempt | null>(null);
  private resultUntil = 0;
  protected readonly showResult = signal(false);
  protected readonly busySensor = signal<Factor | 'PIN' | null>(null);

  protected readonly device = computed<VirtualDevice | undefined>(() => this.devices.devices().find((d) => d.id === this.deviceId()));
  protected readonly state = computed(() => (this.device() ? deviceState(this.device()!) : 'Stopped'));
  protected readonly on = computed(() => this.device()?.status === 'Running');
  protected readonly isAccess = computed(() => this.device()?.type === 'Access');
  protected readonly clock = computed(() => (this.device() ? this.attendance.deviceTime(this.device()!, this.now()) : ''));
  protected readonly autoNow = computed(() => autoState(this.clock().slice(11, 16)));
  protected readonly currentState = computed(() => this.chosenState() ?? this.autoNow());
  protected readonly people = computed(() => this.users.users().filter((u) => u.active));
  /** Chosen person, or the first active employee when none is chosen (e.g. employees added later). */
  protected readonly person = computed<SimUser | undefined>(() => this.users.findByUserId(this.personId()) ?? this.people()[0]);
  protected readonly doors = computed(() => this.access.doors().filter((d) => d.deviceId === this.deviceId()));
  protected readonly queued = computed(() => (this.device() ? this.attendance.queuedCount(this.device()!.id) : 0));
  protected readonly session = computed(() => this.push.sessions()[this.deviceId()]);
  protected readonly screen = computed(() => {
    const a = this.last();
    return a && this.showResult() ? SCREEN[a.result] : null;
  });
  protected readonly recent = computed(() => this.attendance.attempts().filter((a) => a.deviceId === this.deviceId()).slice(0, 5));

  constructor() {
    const timer = setInterval(() => {
      this.now.set(Date.now());
      if (this.showResult() && Date.now() > this.resultUntil) this.showResult.set(false);
    }, 500);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  ngOnInit(): void {
    const first = this.people()[0];
    if (first) this.personId.set(first.userId);
  }

  // ---------- terminal actions ----------

  protected key(k: string): void {
    if (!this.on()) return;
    if (k === 'C') this.entry.set('');
    else if (k === '⌫') this.entry.set(this.entry().slice(0, -1));
    else if (this.entry().length < 9) this.entry.set(this.entry() + k);
  }

  /** OK on the keypad: verify by user ID + PIN. */
  protected pin(): void {
    const id = this.entry() || this.person()?.userId;
    if (!id) return;
    this.verify('Password', id);
    this.entry.set('');
  }

  /** A sensor is used: the person in front is identified (or the typed ID for 1:1). */
  protected sense(f: Factor): void {
    const id = this.entry() || this.person()?.userId;
    if (!id) return;
    this.verify(f, id);
    this.entry.set('');
  }

  protected pickState(s: PunchState): void {
    this.chosenState.set(this.chosenState() === s ? null : s);
  }

  private verify(factor: Factor, userId: string): void {
    const d = this.device();
    if (!d) return;
    const mode = this.combo()
      ? VERIFY_MODES.find((m) => m.key === this.combo())!
      : VERIFY_MODES.find((m) => m.factors.length === 1 && m.factors[0] === factor)!;
    this.busySensor.set(factor === 'Password' ? 'PIN' : factor);
    setTimeout(() => this.busySensor.set(null), 400);

    const attempt = this.attendance.punch({
      device: d,
      userId,
      mode,
      outcome: this.outcome(),
      punchState: this.chosenState() ?? 'Auto',
      reader: d.type === 'Access' && d.direction === 'InOut' ? this.reader() : undefined,
      doorNumber: this.doorNumber(),
      duress: this.duress()
    });
    this.last.set(attempt);
    this.resultUntil = Date.now() + 3500;
    this.showResult.set(true);
    this.chosenState.set(null); // like a real terminal, a chosen state key applies to one punch
  }

  // ---------- helpers ----------

  protected enrolled(u: SimUser): Factor[] {
    return enrolledFactors(u);
  }

  protected photo(a: VerifyAttempt): string | undefined {
    return a.photo ?? this.users.photoOf(a.userId);
  }

  protected ago(iso?: string): string {
    return timeAgo(iso, this.now());
  }

  protected bufferPct(): number {
    const d = this.device();
    return d && d.bufferCapacity ? Math.min(100, Math.round((d.bufferUsed / d.bufferCapacity) * 100)) : 0;
  }

  protected full(): boolean {
    const d = this.device();
    return !!d && isBufferFull(d);
  }

  protected rebootLeft(): number {
    const d = this.device();
    return d?.rebootUntil ? Math.max(0, Math.ceil((Date.parse(d.rebootUntil) - this.now()) / 1000)) : 0;
  }
}
