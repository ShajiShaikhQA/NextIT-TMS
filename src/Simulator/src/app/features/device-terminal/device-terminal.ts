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
import { DeviceUser, VirtualDevice, deviceState, isBufferFull, kindLabel, sampleTemplate, userFingers } from 'src/app/core/models/device';
import { Factor, SimUser, enrolledFactors } from 'src/app/core/models/user';
import { timeAgo } from 'src/app/core/models/time-ago';
import { generateAvatar } from 'src/app/core/models/avatar';
import { AccessService } from 'src/app/core/services/access.service';
import { AttendanceService } from 'src/app/core/services/attendance.service';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { FleetService } from 'src/app/core/services/fleet.service';
import { PushService } from 'src/app/core/services/push.service';
import { ActivityLog } from 'src/app/core/services/activity-log.service';
import { UserStore } from 'src/app/core/services/user-store.service';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';
import { t } from 'src/app/core/i18n/i18n';

/** What the device screen says for each result. */
const SCREEN: Record<AttemptResult, { title: string; detail: string; ok: boolean }> = {
  Match: { title: 'Thank you', detail: '', ok: true },
  'No Match': { title: 'Please try again', detail: 'Verification failed', ok: false },
  'Low Quality': { title: 'Please try again', detail: 'Low quality — present again', ok: false },
  Spoof: { title: 'Access denied', detail: 'Fake / spoof detected', ok: false },
  'Not Enrolled': { title: 'Not enrolled', detail: 'No template for this method', ok: false },
  Expired: { title: 'Access denied', detail: 'User validity expired', ok: false },
  'Unknown User': { title: 'Not registered', detail: 'User ID not found', ok: false },
  Inactive: { title: 'Not activated', detail: 'User is not active', ok: false },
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
  imports: [FormsModule, DecimalPipe, TranslatePipe],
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
  private readonly activity = inject(ActivityLog);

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
  protected readonly kindLabel = kindLabel;
  protected readonly clock = computed(() => (this.device() ? this.attendance.deviceTime(this.device()!, this.now()) : ''));
  protected readonly autoNow = computed(() => autoState(this.clock().slice(11, 16)));
  protected readonly currentState = computed(() => this.chosenState() ?? this.autoNow());
  protected readonly people = computed(() => this.users.users().filter((u) => u.active));
  /** Chosen person, or the first active employee when none is chosen (e.g. employees added later). */
  /** Active users stored on this device (listed first), and the others (the device rejects them as unknown). */
  protected readonly peopleOnDevice = computed(() => {
    const pins = new Set((this.device()?.users ?? []).map((u) => u.pin));
    return this.people().filter((p) => pins.has(p.userId));
  });
  protected readonly peopleElsewhere = computed(() => {
    const pins = new Set((this.device()?.users ?? []).map((u) => u.pin));
    return this.people().filter((p) => !pins.has(p.userId));
  });
  protected readonly person = computed<SimUser | undefined>(
    () => this.users.findByUserId(this.personId()) ?? this.peopleOnDevice()[0] ?? this.people()[0]
  );
  protected readonly doors = computed(() => this.access.doors().filter((d) => d.deviceId === this.deviceId()));
  protected readonly queued = computed(() => (this.device() ? this.attendance.queuedCount(this.device()!.id) : 0));
  protected readonly session = computed(() => this.push.sessions()[this.deviceId()]);
  protected readonly screen = computed(() => {
    const a = this.last();
    return a && this.showResult() ? SCREEN[a.result] : null;
  });
  protected readonly recent = computed(() => this.attendance.attempts().filter((a) => a.deviceId === this.deviceId()).slice(0, 5));

  // ---- users stored on the device, and enrollment ----
  protected readonly fingerNumbers = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
  protected readonly deviceUsers = computed<DeviceUser[]>(() => this.device()?.users ?? []);
  protected readonly enrolling = signal(false);
  protected readonly enrollPersonId = signal('');
  protected readonly enrollPin = signal('');
  protected readonly enrollName = signal('');
  protected readonly enrollUseFinger = signal(true);
  protected readonly enrollFinger = signal(6);
  protected readonly enrollFace = signal(false);
  protected readonly enrollPalm = signal(false);
  protected readonly enrollCard = signal('');
  protected readonly enrollPassword = signal('');
  protected readonly enrollAdmin = signal(false);
  protected readonly enrollMessage = signal<string | null>(null);
  protected readonly enrollBusy = signal(false);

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

  // ---------- enrollment ----------

  protected startEnroll(): void {
    this.enrolling.set(true);
    this.enrollMessage.set(null);
    this.pickEnrollPerson('');
  }

  /** Pre-fill from a sample person, or clear for a new user (next free user ID). */
  protected pickEnrollPerson(id: string): void {
    this.enrollPersonId.set(id);
    const p = this.users.users().find((u) => u.id === id);
    if (p) {
      this.enrollPin.set(p.userId);
      this.enrollName.set(p.name);
      this.enrollCard.set(p.cardNumber ?? '');
      this.enrollPassword.set(p.password ?? '');
    } else {
      const used = this.deviceUsers().map((u) => +u.pin).filter((n) => Number.isFinite(n));
      this.enrollPin.set(String(Math.max(1000, ...used) + 1));
      this.enrollName.set('');
      this.enrollCard.set('');
      this.enrollPassword.set('');
    }
  }

  /** Captures the chosen templates (simulated) and stores the user on the device; it is uploaded to NextIT Bridge next. */
  protected async enroll(): Promise<void> {
    const d = this.device();
    const pin = this.enrollPin().trim();
    const name = this.enrollName().trim();
    if (!d) return;
    if (!/^[0-9A-Za-z]{1,24}$/.test(pin)) return this.enrollMessage.set(t('Enter a user ID (letters and digits).'));
    if (!name) return this.enrollMessage.set(t('Enter a name.'));
    if (!this.enrollUseFinger() && !this.enrollFace() && !this.enrollPalm() && !this.enrollCard().trim() && !this.enrollPassword().trim())
      return this.enrollMessage.set(t('Choose at least one: finger, face, palm, card or password.'));

    this.enrollBusy.set(true);
    const steps: string[] = [];
    if (this.enrollUseFinger()) steps.push(t('Place finger {finger} three times…', { finger: this.enrollFinger() }));
    if (this.enrollFace()) steps.push(t('Look at the camera…'));
    if (this.enrollPalm()) steps.push(t('Hold your palm over the sensor…'));
    for (const step of steps) {
      this.enrollMessage.set(step);
      await new Promise((r) => setTimeout(r, 700));
    }

    const existing = this.deviceUsers().find((u) => u.pin === pin);
    const templates = { ...(existing?.templates ?? {}) };
    if (this.enrollUseFinger()) templates[`F${this.enrollFinger()}`] = sampleTemplate();
    if (this.enrollFace()) templates['FACE'] = sampleTemplate() + sampleTemplate();
    if (this.enrollPalm()) templates['PALM'] = sampleTemplate();
    this.devices.setDeviceUser(d.id, {
      pin,
      name,
      privilege: this.enrollAdmin() ? 'Admin' : 'User',
      card: this.enrollCard().trim() || undefined,
      password: this.enrollPassword().trim() || undefined,
      templates,
      source: 'device',
      uploaded: false,
      enrolledAt: new Date().toISOString()
    });
    this.activity.add(t('User {id} ({name}) enrolled on the device', { id: pin, name }), 'success', d);
    // A new person also joins the simulator's employees, so they can punch at the devices.
    const factors: Factor[] = [
      ...(this.enrollUseFinger() ? (['Fingerprint'] as Factor[]) : []),
      ...(this.enrollFace() ? (['Face'] as Factor[]) : []),
      ...(this.enrollPalm() ? (['Palm'] as Factor[]) : [])
    ];
    const person = this.users.findByUserId(pin);
    if (!person) {
      this.users.create({
        userId: pin,
        name,
        cardNumber: this.enrollCard().trim(),
        password: this.enrollPassword().trim(),
        biometrics: factors,
        validUntil: '',
        photo: generateAvatar(`${pin}-${name}`),
        active: true
      });
    } else {
      const biometrics = [...new Set([...person.biometrics, ...factors])];
      if (biometrics.length !== person.biometrics.length) {
        const { id: _id, ...rest } = person;
        this.users.update(person.id, { ...rest, biometrics });
      }
    }
    this.push.uploadSoon(d.id);
    this.enrollBusy.set(false);
    this.enrolling.set(false);
    this.enrollMessage.set(t('{name} enrolled. Sending to NextIT Bridge…', { name }));
    setTimeout(() => this.enrollMessage.set(null), 4000);
  }

  protected removeUser(pin: string): void {
    const d = this.device();
    if (!d || !confirm(t('Delete user {id} from this device?', { id: pin }))) return;
    this.devices.removeDeviceUser(d.id, pin);
    this.activity.add(t('User {id} deleted on the device', { id: pin }), 'warning', d);
  }

  protected credentials(u: DeviceUser): string {
    const parts: string[] = [];
    const fingers = userFingers(u);
    if (fingers.length) parts.push(t('finger {numbers}', { numbers: fingers.join(',') }));
    if (u.templates['FACE']) parts.push(t('face'));
    if (u.templates['PALM']) parts.push(t('palm'));
    if (u.card) parts.push(t('card'));
    if (u.password) parts.push(t('password'));
    return parts.join(' · ') || '—';
  }

  // ---------- helpers ----------

  protected enrolled(u: SimUser): Factor[] {
    return enrolledFactors(u);
  }

  protected enrolledText(u: SimUser): string {
    return enrolledFactors(u).map((f) => t(f)).join(', ') || t('nothing');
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
