import { Injectable, signal } from '@angular/core';
import { t } from 'src/app/core/i18n/i18n';

/** Lists the simulator keeps in the Bridge database (SIM_Devices, SIM_People, SIM_LogBuffer). */
export type SimCollection = 'devices' | 'people' | 'attempts';
/** Single values kept in SIM_Settings. */
export type SimSettingKey = 'protocol' | 'access' | 'activity';

export type BridgeStatus = 'connecting' | 'connected' | 'offline' | 'switched-off' | 'not-set-up';

export const DEFAULT_BRIDGE_URL = 'http://localhost:7081';

/** The only thing kept in the browser: which NextIT Bridge to use. */
const BRIDGE_KEY = 'nextit.simulator.bridge.v1';
const IMPORTED_KEY = 'nextit.simulator.imported.v1';
const CHUNK = 200;

/** Where versions up to 0.8 kept their data in the browser; read once to move it into Bridge. */
const LEGACY_KEYS: Record<SimCollection | SimSettingKey, string> = {
  devices: 'nextit.simulator.devices.v1',
  people: 'nextit.simulator.users.v1',
  attempts: 'nextit.simulator.attempts.v1',
  protocol: 'nextit.simulator.protocol.v1',
  access: 'nextit.simulator.access.v1',
  activity: 'nextit.simulator.activity.v1'
};

interface SimState {
  devices: unknown[];
  people: unknown[];
  attempts: unknown[];
  settings: Partial<Record<SimSettingKey, unknown>>;
}

interface WithId {
  id: string;
}

/**
 * Connection to NextIT Bridge's Simulator API (Gateway, /sim/api). Loads everything once at start;
 * afterwards the stores hand over their full lists and this service sends only what changed, a moment later.
 * If Bridge is unreachable, changes wait in memory and are retried.
 */
@Injectable({ providedIn: 'root' })
export class SimApi {
  readonly bridgeUrl = signal<string>(readBridgeUrl());
  readonly status = signal<BridgeStatus>('connecting');
  readonly message = signal<string | null>(null);
  readonly saving = signal(false);
  readonly lastSavedAt = signal<string | null>(null);
  /** Records moved from this browser into Bridge on the first connection. */
  readonly imported = signal(0);
  /** True once the data was loaded from Bridge in this session. */
  readonly loaded = signal(false);

  private state: SimState = { devices: [], people: [], attempts: [], settings: {} };
  private readonly synced: Record<SimCollection, Map<string, string>> = { devices: new Map(), people: new Map(), attempts: new Map() };
  private readonly latest: Partial<Record<SimCollection, WithId[]>> = {};
  private readonly latestSettings: Partial<Record<SimSettingKey, unknown>> = {};
  private readonly savedSettings: Partial<Record<SimSettingKey, string>> = {};
  private timer?: ReturnType<typeof setTimeout>;
  private flushing = false;
  private retryMs = 0;

  /** Loads all simulator data from Bridge. Never throws: the outcome is in status() and message(). */
  async load(): Promise<void> {
    const url = this.bridgeUrl();
    this.status.set('connecting');
    try {
      const r = await fetch(`${url}/sim/api/state`, { cache: 'no-store' });
      if (r.status === 503 || r.status === 403) {
        this.status.set(r.status === 503 ? 'not-set-up' : 'switched-off');
        this.message.set((await this.errorText(r)) ?? t('NextIT Bridge answered {status}.', { status: r.status }));
        return;
      }
      if (!r.ok) throw new Error(`HTTP ${r.status}`);
      const s = (await r.json()) as SimState;
      this.state = { devices: s.devices ?? [], people: s.people ?? [], attempts: s.attempts ?? [], settings: s.settings ?? {} };
      for (const c of ['devices', 'people', 'attempts'] as SimCollection[]) {
        this.synced[c] = new Map((this.state[c] as WithId[]).map((x) => [x.id, JSON.stringify(x)]));
      }
      for (const [k, v] of Object.entries(this.state.settings)) this.savedSettings[k as SimSettingKey] = JSON.stringify(v);
      this.status.set('connected');
      this.message.set(null);
      await this.importFromBrowser(url);
      this.loaded.set(true);
    } catch (e) {
      this.status.set('offline');
      this.message.set(t('Cannot reach NextIT Bridge at {url} ({error}). Is the Gateway running?', { url, error: e instanceof Error ? e.message : String(e) }));
    }
  }

  /** Records loaded at start for a store. */
  initial<T>(c: SimCollection): T[] {
    return this.state[c] as T[];
  }

  setting<T>(key: SimSettingKey): T | undefined {
    return this.state.settings[key] as T | undefined;
  }

  /** A store's whole list after a change; only the differences are sent. */
  save(c: SimCollection, items: WithId[]): void {
    this.latest[c] = items;
    this.schedule();
  }

  saveSetting(key: SimSettingKey, value: unknown): void {
    this.latestSettings[key] = value;
    this.schedule();
  }

  /** Switch to another Bridge address; the page reloads to load that Bridge's data. */
  useBridge(url: string): void {
    const clean = url.trim().replace(/\/+$/, '') || DEFAULT_BRIDGE_URL;
    localStorage.setItem(BRIDGE_KEY, clean);
    location.reload();
  }

  retry(): void {
    location.reload();
  }

  // ---------- saving ----------

  private schedule(delay = 400): void {
    if (!this.loaded()) return; // never connected: nothing to save to
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.flush(), delay);
  }

  private async flush(): Promise<void> {
    if (this.flushing) {
      this.schedule(300);
      return;
    }
    this.flushing = true;
    this.saving.set(true);
    try {
      for (const c of ['devices', 'people', 'attempts'] as SimCollection[]) {
        const items = this.latest[c];
        if (!items) continue;
        const now = new Map(items.map((i) => [i.id, JSON.stringify(i)]));
        const upserts = items.filter((i) => this.synced[c].get(i.id) !== now.get(i.id));
        const deletes = [...this.synced[c].keys()].filter((id) => !now.has(id));
        await this.sendChanges(c, upserts, deletes);
        for (const u of upserts) this.synced[c].set(u.id, now.get(u.id)!);
        for (const d of deletes) this.synced[c].delete(d);
        if (this.latest[c] === items) delete this.latest[c];
      }
      for (const key of Object.keys(this.latestSettings) as SimSettingKey[]) {
        const value = this.latestSettings[key];
        const json = JSON.stringify(value);
        if (json !== this.savedSettings[key]) {
          await this.request(`/sim/api/settings/${key}`, 'PUT', json);
          this.savedSettings[key] = json;
        }
        if (this.latestSettings[key] === value) delete this.latestSettings[key];
      }
      this.status.set('connected');
      this.message.set(null);
      this.lastSavedAt.set(new Date().toISOString());
      this.retryMs = 0;
    } catch (e) {
      this.status.set('offline');
      this.message.set(t('Changes not saved yet: NextIT Bridge at {url} is not reachable ({error}). Retrying…', { url: this.bridgeUrl(), error: e instanceof Error ? e.message : String(e) }));
      this.retryMs = Math.min(30000, Math.max(2000, this.retryMs * 2));
      this.flushing = false;
      this.saving.set(false);
      this.schedule(this.retryMs);
      return;
    }
    this.flushing = false;
    this.saving.set(false);
  }

  private async sendChanges(c: SimCollection, upserts: WithId[], deletes: string[]): Promise<void> {
    if (upserts.length === 0 && deletes.length === 0) return;
    for (let i = 0; i < Math.max(upserts.length, 1); i += CHUNK) {
      const part = upserts.slice(i, i + CHUNK);
      await this.request(`/sim/api/${c}/sync`, 'POST', JSON.stringify({ upserts: part, deletes: i === 0 ? deletes : [] }));
    }
  }

  private async request(path: string, method: string, body: string): Promise<void> {
    const r = await fetch(`${this.bridgeUrl()}${path}`, { method, body, headers: { 'Content-Type': 'application/json' } });
    if (!r.ok) throw new Error((await this.errorText(r)) ?? `HTTP ${r.status}`);
  }

  private async errorText(r: Response): Promise<string | null> {
    try {
      const j = (await r.json()) as { error?: string };
      return j.error ?? null;
    } catch {
      return null;
    }
  }

  // ---------- moving old browser data ----------

  /**
   * Versions up to 0.8 kept everything in the browser. On the first connection, when Bridge has no simulator
   * data yet, the browser's data is sent to Bridge once. The browser copy is left as it was.
   */
  private async importFromBrowser(url: string): Promise<void> {
    if (localStorage.getItem(IMPORTED_KEY)) return;
    const empty = this.state.devices.length === 0 && this.state.people.length === 0 && this.state.attempts.length === 0;
    const read = <T>(key: string): T | null => {
      try {
        const raw = localStorage.getItem(key);
        return raw ? (JSON.parse(raw) as T) : null;
      } catch {
        return null;
      }
    };
    if (empty) {
      let count = 0;
      for (const c of ['devices', 'people', 'attempts'] as SimCollection[]) {
        const list = (read<WithId[]>(LEGACY_KEYS[c]) ?? []).filter((x) => x && typeof x.id === 'string');
        if (list.length === 0) continue;
        await this.sendChanges(c, list, []);
        this.state[c] = list;
        this.synced[c] = new Map(list.map((x) => [x.id, JSON.stringify(x)]));
        count += list.length;
      }
      for (const key of ['protocol', 'access', 'activity'] as SimSettingKey[]) {
        if (this.state.settings[key] !== undefined) continue;
        const value = read<unknown>(LEGACY_KEYS[key]);
        if (value === null) continue;
        const json = JSON.stringify(value);
        await this.request(`/sim/api/settings/${key}`, 'PUT', json);
        this.state.settings[key] = value;
        this.savedSettings[key] = json;
      }
      this.imported.set(count);
    }
    localStorage.setItem(IMPORTED_KEY, `${new Date().toISOString()} ${url}`);
  }
}

function readBridgeUrl(): string {
  try {
    return localStorage.getItem(BRIDGE_KEY) || DEFAULT_BRIDGE_URL;
  } catch {
    return DEFAULT_BRIDGE_URL;
  }
}
