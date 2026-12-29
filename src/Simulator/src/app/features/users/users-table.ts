import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { NgbModal } from '@ng-bootstrap/ng-bootstrap';

import { SharedModule } from 'src/app/theme/shared/shared.module';
import { toJpeg } from 'src/app/core/models/avatar';
import { FACTOR_ICONS, SimUser, enrolledFactors } from 'src/app/core/models/user';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { UserStore } from 'src/app/core/services/user-store.service';
import { PhotoLibrary } from 'src/app/core/services/photo-library.service';
import { UserForm } from '../verification/user-form/user-form';
import { t } from 'src/app/core/i18n/i18n';

/**
 * The simulator's users (people who can stand at the devices), with the devices each one is stored on.
 * Used by the Users page and the Punch Terminal's Users tab. With a device id, the list starts filtered to that device.
 */
@Component({
  selector: 'app-users-table',
  imports: [SharedModule, FormsModule],
  templateUrl: './users-table.html',
  styles: [
    `
      .emp-photo {
        width: 32px;
        height: 32px;
        border-radius: 50%;
        object-fit: cover;
      }
    `
  ]
})
export class UsersTable {
  protected readonly devices = inject(DeviceStore);
  protected readonly users = inject(UserStore);
  private readonly library = inject(PhotoLibrary);
  private readonly modals = inject(NgbModal);

  /** Device chosen elsewhere on the page ('' = none): highlighted, and the list follows it. */
  readonly deviceId = input('');

  protected readonly factorIcons = FACTOR_ICONS;
  protected readonly enrolled = enrolledFactors;
  protected readonly today = new Date().toISOString().slice(0, 10);

  /** '' = all users, '-' = on no device, else a device id. */
  protected readonly userDevice = signal('');
  protected readonly userFilter = signal<'all' | 'active' | 'inactive'>('all');
  protected readonly userSearch = signal('');
  protected readonly userLimit = signal(25);
  protected readonly generateCount = signal(10);
  protected readonly importMessage = signal('');
  protected readonly photoBusy = signal(false);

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

  constructor() {
    // Follow the device chosen on the page.
    effect(() => this.userDevice.set(this.deviceId()));
  }

  protected addUser(): void {
    this.modals.open(UserForm, { size: 'lg', backdrop: 'static' });
  }

  protected editUser(u: SimUser): void {
    const ref = this.modals.open(UserForm, { size: 'lg', backdrop: 'static' });
    ref.componentInstance.user = u;
  }

  protected removeUser(u: SimUser): void {
    this.users.remove(u.id);
  }

  protected generate(): void {
    const n = Math.max(1, Math.min(500, Number(this.generateCount()) || 10));
    this.users.generateRandom(n);
  }

  /** Drawn avatars → photos from Bridge's photo folder. */
  protected async usePhotoFolder(): Promise<void> {
    this.photoBusy.set(true);
    try {
      const n = await this.users.usePhotoFolder();
      const lib = this.library;
      this.importMessage.set(
        !lib.configured()
          ? t('No photo folder is set. In NextIT Bridge open Settings → Simulator → Photo folder, enter the folder and save.')
          : lib.files().length === 0
            ? t('The photo folder has no images Bridge can read (JPG, PNG, WEBP, GIF or BMP), or the folder was not found.')
            : n === 0
              ? t('Every user already has a photo. New users get the next photo from the folder automatically.')
              : t('{count} user(s) got a photo from the folder ({images} image(s) in it). New users get the next photo automatically.', { count: n, images: lib.files().length })
      );
    } finally {
      this.photoBusy.set(false);
    }
  }

  /**
   * Bulk photo import: pick many image files; they replace the drawn avatars, in list order.
   * Use photos you have the rights to (consenting staff, licensed or generated faces).
   */
  protected async importPhotos(event: Event): Promise<void> {
    const inputEl = event.target as HTMLInputElement;
    const files = [...(inputEl.files ?? [])].filter((f) => f.type.startsWith('image/'));
    inputEl.value = '';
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
    this.importMessage.set(`${photos.size} photo(s) assigned.` + (left > 0 ? ` ${left} not used (no more users with a drawn avatar).` : ''));
  }
}
