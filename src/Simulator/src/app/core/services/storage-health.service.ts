import { Injectable, signal } from '@angular/core';

/**
 * Browser storage (localStorage) holds about 5 MB per site. When it is full, saves fail silently and
 * data disappears after a reload. Every store writes through here so the UI can warn about it.
 */
@Injectable({ providedIn: 'root' })
export class StorageHealth {
  /** Last failed key, or null when all writes succeed. */
  readonly failedKey = signal<string | null>(null);

  write(key: string, value: unknown): boolean {
    try {
      localStorage.setItem(key, JSON.stringify(value));
      if (this.failedKey() === key) this.failedKey.set(null);
      return true;
    } catch {
      this.failedKey.set(key);
      return false;
    }
  }

  /** Approximate size of everything the simulator keeps in the browser, in KB. */
  usedKb(): number {
    let n = 0;
    for (let i = 0; i < localStorage.length; i++) {
      const k = localStorage.key(i) ?? '';
      n += k.length + (localStorage.getItem(k)?.length ?? 0);
    }
    return Math.round((n * 2) / 1024);
  }
}
