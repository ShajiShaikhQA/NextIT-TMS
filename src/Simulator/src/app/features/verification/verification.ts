import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NgbModal } from '@ng-bootstrap/ng-bootstrap';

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
import { toJpeg } from 'src/app/core/models/avatar';
import { FACTOR_ICONS, SimUser, enrolledFactors } from 'src/app/core/models/user';
import { AttendanceService } from 'src/app/core/services/attendance.service';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { UserStore } from 'src/app/core/services/user-store.service';
import { PhotoLibrary } from 'src/app/core/services/photo-library.service';
import { AccessService } from 'src/app/core/services/access.service';
import { UserForm } from './user-form/user-form';
import { DeviceTerminal } from '../device-terminal/device-terminal';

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
  imports: [SharedModule, FormsModule, RouterLink, DeviceTerminal],
  templateUrl: './verification.html',
  styleUrl: './verification.scss'
})
export class Verification {
  protected readonly devices = inject(DeviceStore);
  protected readonly users = inject(UserStore);
  protected readonly attendance = inject(AttendanceService);
  private readonly access = inject(AccessService);
  private readonly modals = inject(NgbModal);
  private readonly library = inject(PhotoLibrary);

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
  /** Users list device filter: '' = all users, '-' = on no device, else a device id. Follows the device chosen at the top. */
  protected readonly userDevice = signal('');
  protected readonly generateCount = signal(10);
  protected readonly userFilter = signal<'all' | 'active' | 'inactive'>('all');
  protected readonly userSearch = signal('');
  protected readonly userLimit = signal(25);
  protected readonly tab = signal<'employees' | 'logs'>('logs');
  protected readonly importMessage = signal('');
  protected readonly photoBusy = signal(false);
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
  /** Devices each user ID is stored on. */
  protected readonly devicesByUser = computed(() => {
    const map = new Map<string, { id: string; name: string }[]>();
    for (const d of this.devices.devices())
      for (const u of d.users ?? []) map.set(u.pin, [...(map.get(u.pin) ?? []), { id: d.id, name: d.name }]);
    return map;
  });

  protected readonly filteredUsers = computed(() => {
    const q = this.userSearch().trim().toLowerCase();
    const f = this.userFilter();
    const dev = this.userDevice();
    const on = this.devicesByUser();
    return this.users
      .users()
      .filter((u) => !dev || (dev === '-' ? !on.has(u.userId) : (on.get(u.userId) ?? []).some((x) => x.id === dev)))
      .filter((u) => f === 'all' || (f === 'active' ? u.active : !u.active))
      .filter((u) => !q || u.name.toLowerCase().includes(q) || u.userId.includes(q));
  });
  protected readonly visibleUsers = computed(() => this.filteredUsers().slice(0, this.userLimit()));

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
    this.userDevice.set(id);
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

  protected addUser(): void {
    this.modals.open(UserForm, { size: 'lg', backdrop: 'static' });
  }

  protected editUser(u: SimUser): void {
    const ref = this.modals.open(UserForm, { size: 'lg', backdrop: 'static' });
    ref.componentInstance.user = u;
  }

  protected generate(): void {
    const n = Math.max(1, Math.min(500, Number(this.generateCount()) || 10));
    this.users.generateRandom(n);
  }

  /** Photo "captured" with an attempt: the employee's photo. */
  protected photo(a: VerifyAttempt): string | undefined {
    return a.result === 'Device Off' ? undefined : (a.photo ?? this.users.photoOf(a.userId));
  }

  /** Short label for the compact mode buttons. */
  protected short(label: string): string {
    return label.replace('Fingerprint', 'FP').replace('Password / PIN', 'PIN').replace('Password', 'PIN');
  }

  /**
   * Bulk photo import: pick many image files; they replace the illustrated avatars of employees,
   * in list order. Use photos you have the rights to (consenting staff, licensed or AI-generated faces).
   */
  protected async importPhotos(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const files = [...(input.files ?? [])].filter((f) => f.type.startsWith('image/'));
    input.value = '';
    const targets = this.users.users().filter((u) => u.photo.startsWith('data:image/svg'));
    const pairs = targets.slice(0, files.length).map((u, i) => [u, files[i]] as const);
    const photos = new Map<string, string>();
    for (const [u, f] of pairs) {
      const url = await new Promise<string>((res) => {
        const r = new FileReader();
        r.onload = () => res(r.result as string);
        r.readAsDataURL(f);
      });
      try {
        photos.set(u.id, await toJpeg(url, 160, 0.75));
      } catch {
        // skip unreadable files
      }
    }
    this.users.setPhotos(photos);
    const left = files.length - photos.size;
    this.importMessage.set(
      `${photos.size} photo(s) assigned.` + (left > 0 ? ` ${left} not used (no more users with an illustrated avatar).` : '')
    );
  }

  /** Drawn avatars → photos from Bridge's photo folder. */
  protected async usePhotoFolder(): Promise<void> {
    this.photoBusy.set(true);
    try {
      const n = await this.users.usePhotoFolder();
      const lib = this.library;
      this.importMessage.set(
        !lib.configured()
          ? 'No photo folder is set. In NextIT Bridge open Settings → Simulator → Photo folder, enter the folder and save.'
          : lib.files().length === 0
            ? 'The photo folder has no images Bridge can read (JPG, PNG, WEBP, GIF or BMP), or the folder was not found.'
            : n === 0
              ? 'Every user already has a photo. New users get the next photo from the folder automatically.'
              : `${n} user(s) got a photo from the folder (${lib.files().length} image(s) in it). New users get the next photo automatically.`
      );
    } finally {
      this.photoBusy.set(false);
    }
  }

  protected removeUser(u: SimUser): void {
    this.users.remove(u.id);
    if (this.userId() === u.userId) this.userId.set('');
  }

  protected screenTitle(a: VerifyAttempt, title: string): string {
    return a.result === 'Match' && a.door ? 'Access granted' : title;
  }

  protected resultClass(r: AttemptResult): string {
    return r === 'Match' ? 'bg-success' : r === 'Device Off' || r === 'Buffer Full' ? 'bg-secondary' : 'bg-danger';
  }
}
