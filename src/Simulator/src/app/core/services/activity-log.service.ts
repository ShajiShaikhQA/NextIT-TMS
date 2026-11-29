import { Injectable, signal } from '@angular/core';

export type ActivityLevel = 'info' | 'success' | 'warning' | 'danger';

export interface ActivityEntry {
  id: string;
  at: string;
  deviceId?: string;
  deviceName?: string;
  serialNumber?: string;
  message: string;
  level: ActivityLevel;
}

const STORAGE_KEY = 'nextit.simulator.activity.v1';
const MAX_ENTRIES = 500;

/** Running log of what happened to the fleet (start, stop, network loss, buffer full …). Newest first. */
@Injectable({ providedIn: 'root' })
export class ActivityLog {
  private readonly _entries = signal<ActivityEntry[]>(this.load());
  readonly entries = this._entries.asReadonly();

  add(message: string, level: ActivityLevel = 'info', device?: { id: string; name: string; serialNumber: string }): void {
    const entry: ActivityEntry = {
      id: crypto.randomUUID(),
      at: new Date().toISOString(),
      deviceId: device?.id,
      deviceName: device?.name,
      serialNumber: device?.serialNumber,
      message,
      level
    };
    this.save([entry, ...this._entries()].slice(0, MAX_ENTRIES));
  }

  clear(): void {
    this.save([]);
  }

  private save(entries: ActivityEntry[]): void {
    this._entries.set(entries);
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(entries));
    } catch {
      // keep in memory only
    }
  }

  private load(): ActivityEntry[] {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      return raw ? (JSON.parse(raw) as ActivityEntry[]) : [];
    } catch {
      return [];
    }
  }
}
