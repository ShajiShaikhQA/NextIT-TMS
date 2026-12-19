import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { SharedModule } from 'src/app/theme/shared/shared.module';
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
import { STATE_BADGE, deviceState } from 'src/app/core/models/device';
import { FACTOR_ICONS, SimUser, enrolledFactors } from 'src/app/core/models/user';
import { AttendanceService } from 'src/app/core/services/attendance.service';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { UserStore } from 'src/app/core/services/user-store.service';
import { AccessService } from 'src/app/core/services/access.service';
import { DeviceTerminal } from '../device-terminal/device-terminal';
import { UsersTable } from '../users/users-table';

/** Text on the simulated device screen for each result. */
const SCREEN_TEXT: Record<AttemptResult, { title: string; detail: string; ok: boolean }> = {
  Match: { title: 'Thank you', detail: '', ok: true },
  'No Match': { title: 'Please try again', detail: 'Verification failed', ok: false },
  'Low Quality': { title: 'Please try again', detail: 'Low quality — present again', ok: false },
  Spoof: { title: 'Access denied', detail: 'Fake / spoof detected', ok: false },
  'Not Enrolled': { title: 'Not enrolled', detail: 'User has no template for this mode', ok: false },
  Expired: { title: 'Access denied', detail: 'User validity expired', ok: false },
  'Unknown User': { title: 'Not registered', detail: 'User ID not found on device', ok: false },
  Inactive: { title: 'Not activated', detail: 'User is not active — activate on the Users list', ok: false },
  'Device Off': { title: 'No response', detail: 'Device is stopped or rebooting', ok: false },
  'Buffer Full': { title: 'Log full', detail: 'Attendance log is full — clear the buffer', ok: false },
  'No Access': { title: 'Access denied', detail: 'No access group for this door', ok: false },
  'Outside Time Zone': { title: 'Access denied', detail: 'Outside the allowed time', ok: false },
  Holiday: { title: 'Access denied', detail: 'Holiday — access not allowed', ok: false },
  'Anti-passback': { title: 'Access denied', detail: 'Anti-passback violation', ok: false },
  'Door Locked': { title: 'Door locked', detail: 'Door is in lock-down mode', ok: false }
};

@Component({
  selector: 'app-verification',
  imports: [SharedModule, FormsModule, RouterLink, DeviceTerminal, UsersTable],
  templateUrl: './verification.html',
  styleUrl: './verification.scss'
})
export class Verification {
  protected readonly devices = inject(DeviceStore);
  protected readonly users = inject(UserStore);
  protected readonly attendance = inject(AttendanceService);
  private readonly access = inject(AccessService);

  protected readonly modes = VERIFY_MODES;
  protected readonly outcomes = OUTCOMES;
  protected readonly punchStates = PUNCH_STATES;
  protected readonly autoRules = AUTO_STATE_RULES;
  protected readonly factorIcons = FACTOR_ICONS;
  protected readonly stateBadge = STATE_BADGE;
  protected readonly devState = deviceState;
  protected readonly enrolled = enrolledFactors;

  // ---- console selections ----
  protected readonly deviceId = signal('');
  protected readonly userId = signal('');
  protected readonly modeKey = signal(VERIFY_MODES[0].key);
  protected readonly outcome = signal<Outcome>('Auto');
  protected readonly punchState = signal<PunchState | 'Auto'>('Auto');
  // Access devices
  protected readonly reader = signal<'In' | 'Out'>('In');
  protected readonly doorNumber = signal(1);
  protected readonly duress = signal(false);
  protected readonly deviceDoors = computed(() => {
    const d = this.device();
    return d ? this.access.doors().filter((x) => x.deviceId === d.id) : [];
  });
  /** Punch log device filter ('' = all devices). Follows the device chosen at the top. */
  protected readonly filterDevice = signal('');
  protected readonly tab = signal<'employees' | 'logs'>('logs');
  protected readonly limit = signal(20);

  protected readonly now = signal(Date.now());
  protected readonly lastAttempt = signal<VerifyAttempt | null>(null);

  protected readonly device = computed(() => this.devices.devices().find((d) => d.id === this.deviceId()) ?? null);
  protected readonly mode = computed(() => VERIFY_MODES.find((m) => m.key === this.modeKey())!);
  protected readonly selectedUser = computed<SimUser | undefined>(() => this.users.findByUserId(this.userId()));
  protected readonly deviceClock = computed(() => {
    const d = this.device();
    return d ? this.attendance.deviceTime(d, this.now()) : '';
  });
  protected readonly autoStateNow = computed(() => autoState(this.deviceClock().slice(11, 16)));
  protected readonly screen = computed(() => {
    const a = this.lastAttempt();
    return a ? SCREEN_TEXT[a.result] : null;
  });

  /** Users stored on the chosen device. */
  protected readonly usersOnDevice = computed(() => this.device()?.users?.length ?? 0);

  /** Newest punches on any device, shown under the device screen. */
  protected readonly recent = computed(() => this.attendance.attempts().slice(0, 6));

  protected readonly attempts = computed(() => {
    const f = this.filterDevice();
    return this.attendance.attempts().filter((a) => !f || a.deviceId === f).slice(0, this.limit());
  });
  protected readonly attemptCount = computed(() => {
    const f = this.filterDevice();
    return f ? this.attendance.attempts().filter((a) => a.deviceId === f).length : this.attendance.attempts().length;
  });

  /** Choosing a device at the top also shows its punches and its users below. */
  protected selectDevice(id: string): void {
    this.deviceId.set(id);
    this.filterDevice.set(id);
  }

  protected deviceName(id: string): string {
    return this.devices.devices().find((d) => d.id === id)?.name ?? '';
  }

  constructor() {
    const first = this.devices.devices().find((d) => d.status === 'Running') ?? this.devices.devices()[0];
    if (first) this.selectDevice(first.id);
    const u = this.users.users()[0];
    if (u) this.userId.set(u.userId);
    // Open the employee list when there is nobody to punch yet, otherwise the punch log.
    if (this.users.count() === 0) this.tab.set('employees');

    const timer = setInterval(() => this.now.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  protected verify(): void {
    const d = this.device();
    if (!d || !this.userId().trim()) return;
    this.lastAttempt.set(
      this.attendance.punch({
        device: d,
        userId: this.userId(),
        mode: this.mode(),
        outcome: this.outcome(),
        punchState: this.punchState(),
        reader: d.type === 'Access' && d.direction === 'InOut' ? this.reader() : undefined,
        doorNumber: this.doorNumber(),
        duress: this.duress()
      })
    );
  }


  /** Photo "captured" with an attempt: the employee's photo. */
  protected photo(a: VerifyAttempt): string | undefined {
    return a.result === 'Device Off' ? undefined : (a.photo ?? this.users.photoOf(a.userId));
  }

  /** Short label for the compact mode buttons. */
  protected short(label: string): string {
    return label.replace('Fingerprint', 'FP').replace('Password / PIN', 'PIN').replace('Password', 'PIN');
  }


  protected screenTitle(a: VerifyAttempt, title: string): string {
    return a.result === 'Match' && a.door ? 'Access granted' : title;
  }

  protected resultClass(r: AttemptResult): string {
    return r === 'Match' ? 'bg-success' : r === 'Device Off' || r === 'Buffer Full' ? 'bg-secondary' : 'bg-danger';
  }
}
