import { Injectable, inject, signal } from '@angular/core';
import { toJpeg } from '../models/avatar';
import { SimApi } from './sim-api.service';

/**
 * Photos for new simulator users, from the photo folder set in NextIT Bridge (Settings → Simulator → Photo folder).
 * Bridge's Gateway lists the folder and serves one file at a time; the chosen photo is copied into the user
 * (as a small JPEG), so it stays even if the folder changes. The same photo is what the terminal "captures" at a punch.
 */
@Injectable({ providedIn: 'root' })
export class PhotoLibrary {
  private readonly api = inject(SimApi);

  /** File names in the folder (empty when no folder is set or Bridge can't read it). */
  readonly files = signal<string[]>([]);
  readonly configured = signal(false);
  private loaded?: Promise<void>;
  /** Names handed out but maybe not saved on a user yet (several users created at once). */
  private readonly reserved = new Set<string>();

  refresh(): Promise<void> {
    this.loaded = (async () => {
      try {
        const r = await fetch(`${this.api.bridgeUrl()}/sim/api/photos`, { cache: 'no-store' });
        if (!r.ok) throw new Error(`HTTP ${r.status}`);
        const body = (await r.json()) as { configured: boolean; files: string[] };
        this.configured.set(body.configured);
        this.files.set(body.files ?? []);
      } catch {
        // Older Bridge or no folder: users keep drawn avatars.
        this.configured.set(false);
        this.files.set([]);
      }
    })();
    return this.loaded;
  }

  /**
   * Next photo for a new user: the first file no user has yet (in name order); when all are used, they are used again.
   * Returns the file name and the photo as a JPEG data URL, or null when there is no folder or the file can't be read.
   */
  async next(used: Iterable<string>): Promise<{ file: string; photo: string } | null> {
    await (this.loaded ?? this.refresh());
    const files = this.files();
    if (files.length === 0) return null;
    const taken = new Set([...used, ...this.reserved]);
    const free = files.filter((f) => !taken.has(f));
    const counts = new Map<string, number>();
    for (const f of [...used, ...this.reserved]) counts.set(f, (counts.get(f) ?? 0) + 1);
    const file = free[0] ?? [...files].sort((a, b) => (counts.get(a) ?? 0) - (counts.get(b) ?? 0))[0];
    this.reserved.add(file);
    try {
      return { file, photo: await this.photo(file) };
    } catch {
      return null;
    } finally {
      this.reserved.delete(file);
    }
  }

  private async photo(file: string): Promise<string> {
    const r = await fetch(`${this.api.bridgeUrl()}/sim/api/photos/${encodeURIComponent(file)}`);
    if (!r.ok) throw new Error(`HTTP ${r.status}`);
    const blob = await r.blob();
    const url = URL.createObjectURL(blob);
    try {
      return await toJpeg(url, 240, 0.8);
    } finally {
      URL.revokeObjectURL(url);
    }
  }
}
