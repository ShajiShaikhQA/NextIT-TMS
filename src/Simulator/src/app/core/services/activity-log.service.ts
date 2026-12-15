import { Injectable, inject, signal } from '@angular/core';
import { SimApi } from './sim-api.service';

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

const MAX_ENTRIES = 500;

/** Running log of what happened to the fleet (start, stop, network loss, buffer full …). Newest first. */
@Injectable({ providedIn: 'root' })
export class ActivityLog {
  private readonly api = inject(SimApi);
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
    this.api.saveSetting('activity', entries);
  }

  private load(): ActivityEntry[] {
    return this.api.setting<ActivityEntry[]>('activity') ?? [];
  }
}
