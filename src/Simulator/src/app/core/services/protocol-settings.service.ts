import { Injectable, inject, signal } from '@angular/core';
import { SimApi } from './sim-api.service';
import { DEFAULT_PROTOCOL_SETTINGS, ProtocolSettings } from '../models/protocol';


@Injectable({ providedIn: 'root' })
export class ProtocolSettingsStore {
  private readonly api = inject(SimApi);
  /** True once, when the settings were just moved from the test server to NextIT Bridge. */
  // Declared before _settings: load() sets it.
  movedToBridge = false;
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

  /** Devices send to NextIT Bridge (the same Gateway the simulator keeps its data in). */
  useBridge(): void {
    this.movedToBridge = this._settings().mode !== 'http';
    this.update({ mode: 'http', serverUrl: this.api.bridgeUrl(), enabled: true });
  }

  private load(): ProtocolSettings {
    const saved = this.api.setting<Partial<ProtocolSettings>>('protocol');
    const s: ProtocolSettings = { ...DEFAULT_PROTOCOL_SETTINGS, ...(saved ?? {}) };
    if (saved && (saved.revision ?? 1) < 2) {
      // Older versions defaulted to the built-in test server (mock) and port 8081. The simulator now runs on NextIT Bridge,
      // so its devices talk to Bridge too. Done once; "Built-in mock" can still be chosen again on the Protocol page.
      s.mode = 'http';
      s.serverUrl = this.api.bridgeUrl();
      s.revision = 2;
      this.movedToBridge = saved.mode !== 'http';
      queueMicrotask(() => this.api.saveSetting('protocol', s));
    }
    return s;
  }
}
