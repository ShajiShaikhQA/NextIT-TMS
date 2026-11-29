import { Injectable, signal } from '@angular/core';
import { DEFAULT_PROTOCOL_SETTINGS, ProtocolSettings } from '../models/protocol';

const STORAGE_KEY = 'nextit.simulator.protocol.v1';

@Injectable({ providedIn: 'root' })
export class ProtocolSettingsStore {
  private readonly _settings = signal<ProtocolSettings>(this.load());
  readonly settings = this._settings.asReadonly();

  update(changes: Partial<ProtocolSettings>): void {
    const next = { ...this._settings(), ...changes };
    next.serverUrl = next.serverUrl.trim().replace(/\/+$/, '');
    next.batchSize = Math.max(1, Math.min(500, Number(next.batchSize) || 50));
    next.mockFailRate = Math.max(0, Math.min(100, Number(next.mockFailRate) || 0));
    this._settings.set(next);
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
    } catch {
      // memory only
    }
  }

  private load(): ProtocolSettings {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      return raw ? { ...DEFAULT_PROTOCOL_SETTINGS, ...JSON.parse(raw) } : DEFAULT_PROTOCOL_SETTINGS;
    } catch {
      return DEFAULT_PROTOCOL_SETTINGS;
    }
  }
}
