import { Injectable, inject, signal } from '@angular/core';
import { SimApi } from './sim-api.service';
import { DEFAULT_PROTOCOL_SETTINGS, ProtocolSettings } from '../models/protocol';


@Injectable({ providedIn: 'root' })
export class ProtocolSettingsStore {
  private readonly api = inject(SimApi);
  private readonly _settings = signal<ProtocolSettings>(this.load());
  readonly settings = this._settings.asReadonly();

  update(changes: Partial<ProtocolSettings>): void {
    const next = { ...this._settings(), ...changes };
    next.serverUrl = next.serverUrl.trim().replace(/\/+$/, '');
    next.batchSize = Math.max(1, Math.min(500, Number(next.batchSize) || 50));
    next.mockFailRate = Math.max(0, Math.min(100, Number(next.mockFailRate) || 0));
    this._settings.set(next);
    this.api.saveSetting('protocol', next);
  }

  private load(): ProtocolSettings {
    return { ...DEFAULT_PROTOCOL_SETTINGS, ...(this.api.setting<Partial<ProtocolSettings>>('protocol') ?? {}) };
  }
}
