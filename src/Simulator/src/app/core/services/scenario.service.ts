import { Injectable, computed, inject, signal } from '@angular/core';

import { PunchState, VERIFY_MODES, VerifyAttempt } from '../models/attendance';
import { VirtualDevice } from '../models/device';
import { ScenarioConfig, ScenarioEvent, ScenarioRun, SCENARIOS } from '../models/scenario';
import { SimUser, enrolledFactors } from '../models/user';
import { ActivityLog } from './activity-log.service';
import { AttendanceService } from './attendance.service';
import { DeviceStore } from './device-store.service';
import { FleetService } from './fleet.service';
import { UserStore } from './user-store.service';
import { t } from 'src/app/core/i18n/i18n';

const rand = (min: number, max: number) => min + Math.random() * (max - min);
const pick = <T>(list: T[]): T => list[Math.floor(Math.random() * list.length)];
const pad = (n: number) => String(n).padStart(2, '0');

/** "YYYY-MM-DD" + minutes from midnight (may exceed 24h for next day) → "YYYY-MM-DD HH:mm:ss". */
function stamp(date: string, minutes: number): string {
  const [y, m, d] = date.split('-').map(Number);
  const t = new Date(Date.UTC(y, m - 1, d, 0, 0, 0) + Math.round(minutes * 60) * 1000);
  return `${t.getUTCFullYear()}-${pad(t.getUTCMonth() + 1)}-${pad(t.getUTCDate())} ${pad(t.getUTCHours())}:${pad(t.getUTCMinutes())}:${pad(t.getUTCSeconds())}`;
}

/**
 * Builds a list of punches for a scenario and plays it through the normal punch path
 * (same checks, buffer and Push upload as a person at the console).
 */
@Injectable({ providedIn: 'root' })
export class ScenarioService {
  private readonly devices = inject(DeviceStore);
  private readonly users = inject(UserStore);
  private readonly attendance = inject(AttendanceService);
  private readonly fleet = inject(FleetService);
  private readonly activity = inject(ActivityLog);

  private readonly _run = signal<ScenarioRun | null>(null);
  readonly run = this._run.asReadonly();
  private readonly _feed = signal<VerifyAttempt[]>([]);
  /** Last attempts of the running scenario, newest first. */
  readonly feed = this._feed.asReadonly();
  readonly busy = computed(() => ['running', 'paused'].includes(this._run()?.status ?? ''));

  private queue: ScenarioEvent[] = [];
  private timer?: ReturnType<typeof setInterval>;
  private speed = 10;
  private loadEnd = 0;
  private loadCfg?: ScenarioConfig;

  /** Build the events without running them (for the preview count). */
  plan(cfg: ScenarioConfig): { events: ScenarioEvent[]; warning?: string } {
    const devices = this.devices.devices().filter((d) => cfg.deviceIds.includes(d.id));
    if (devices.length === 0) return { events: [], warning: t('Pick at least one device.') };
    let people = this.users.users().filter((u) => u.active);
    if (people.length === 0) return { events: [], warning: t('No active users. Generate and activate users on the Punch Terminal page.') };
    if (cfg.employees > 0) people = [...people].sort(() => Math.random() - 0.5).slice(0, cfg.employees);
    if (cfg.type === 'load') return { events: [] };

    const ins = devices.filter((d) => d.direction !== 'Out');
    const outs = devices.filter((d) => d.direction !== 'In');
    const inDev = () => pick(ins.length ? ins : devices);
    const outDev = () => pick(outs.length ? outs : devices);
    const share = (u: SimUser, i: number) => i < Math.round((people.length * cfg.percent) / 100);
    const shuffled = [...people].sort(() => Math.random() - 0.5);

    const ev: ScenarioEvent[] = [];
    const add = (d: VirtualDevice, u: SimUser, minutes: number, state: PunchState, outcome: ScenarioEvent['outcome'] = 'Auto') =>
      ev.push({ deviceId: d.id, userId: u.userId, modeKey: this.modeFor(u), outcome, punchState: state, at: stamp(cfg.date, minutes) });
    const [sh, sm] = cfg.shiftStart.split(':').map(Number);
    const shift = sh * 60 + sm;

    shuffled.forEach((u, i) => {
      const special = share(u, i);
      switch (cfg.type) {
        case 'full-day':
        case 'missed-punches': {
          const skipIn = cfg.type === 'missed-punches' && special && Math.random() < 0.3;
          const skipOut = cfg.type === 'missed-punches' && special && !skipIn;
          if (!skipIn) add(inDev(), u, rand(450, 495), 'Check-In');
          add(outDev(), u, rand(715, 735), 'Break-Out');
          add(inDev(), u, rand(775, 795), 'Break-In');
          if (!skipOut) add(outDev(), u, rand(960, 1050), 'Check-Out');
          break;
        }
        case 'morning-rush': {
          const t = rand(450, 495);
          if (Math.random() < cfg.percent / 100) add(inDev(), u, t - 0.1, 'Check-In', 'No Match');
          add(inDev(), u, t, 'Check-In');
          break;
        }
        case 'late-arrivals':
          add(inDev(), u, special ? shift + rand(10, 90) : shift - rand(5, 40), 'Check-In');
          break;
        case 'night-shift':
          add(inDev(), u, rand(1305, 1335), 'Check-In');
          add(outDev(), u, 1440 + rand(345, 390), 'Check-Out');
          break;
        case 'duplicates': {
          const t = rand(450, 495);
          add(inDev(), u, t, 'Check-In');
          if (special) add(inDev(), u, t + rand(0.05, 0.5), 'Check-In');
          break;
        }
        case 'failures': {
          const t = rand(450, 495);
          if (special) add(inDev(), u, t - 0.2, 'Check-In', pick(['No Match', 'Low Quality', 'Spoof', 'Not Enrolled'] as const));
          add(inDev(), u, t, 'Check-In');
          break;
        }
      }
    });
    ev.sort((a, b) => (a.at! < b.at! ? -1 : 1));
    return { events: ev };
  }

  start(cfg: ScenarioConfig): string | null {
    if (this.busy()) return t('A scenario is already running.');
    const { events, warning } = this.plan(cfg);
    if (warning) return warning;
    if (cfg.autoStart) this.prepareDevices(cfg.deviceIds);

    const info = SCENARIOS.find((s) => s.type === cfg.type)!;
    this.queue = events;
    this.speed = cfg.speed;
    this.loadCfg = cfg.type === 'load' ? cfg : undefined;
    this.loadEnd = cfg.type === 'load' ? Date.now() + cfg.loadSeconds * 1000 : 0;
    if (cfg.type === 'load') this.speed = cfg.loadRate;

    this._feed.set([]);
    this._run.set({
      id: crypto.randomUUID(),
      name: info.name,
      startedAt: new Date().toISOString(),
      total: cfg.type === 'load' ? cfg.loadRate * cfg.loadSeconds : events.length,
      done: 0,
      matched: 0,
      failed: 0,
      status: 'running'
    });
    this.activity.add(t('Scenario started: {name} ({count} punches)', { name: t(info.name), count: this._run()!.total }), 'info');
    this.loop();
    return null;
  }

  pause(): void {
    const r = this._run();
    if (r?.status === 'running') {
      clearInterval(this.timer);
      this._run.set({ ...r, status: 'paused' });
    }
  }

  resume(): void {
    const r = this._run();
    if (r?.status === 'paused') {
      if (this.loadCfg) this.loadEnd = Date.now() + ((r.total - r.done) / Math.max(1, this.speed)) * 1000;
      this._run.set({ ...r, status: 'running' });
      this.loop();
    }
  }

  stop(): void {
    clearInterval(this.timer);
    const r = this._run();
    if (r && this.busy()) {
      this._run.set({ ...r, status: 'stopped', finishedAt: new Date().toISOString() });
      this.activity.add(t('Scenario stopped: {name} ({done}/{total})', { name: t(r.name), done: r.done, total: r.total }), 'warning');
    }
    this.queue = [];
  }

  // ---------- playback ----------

  private loop(): void {
    clearInterval(this.timer);
    // 10 ticks a second; each tick plays speed/10 events (speed 0 = 200 per tick).
    let carry = 0;
    this.timer = setInterval(() => {
      carry += this.speed > 0 ? this.speed / 10 : 200;
      let n = Math.floor(carry);
      carry -= n;
      while (n-- > 0 && this.next()) {
        /* play */
      }
    }, 100);
  }

  /** Play one event. Returns false when the scenario is over. */
  private next(): boolean {
    const r = this._run();
    if (!r || r.status !== 'running') return false;

    let e: ScenarioEvent | undefined;
    if (this.loadCfg) {
      if (r.done >= r.total || Date.now() > this.loadEnd + 2000) return this.finish();
      e = this.loadEvent(this.loadCfg);
      if (!e) return this.finish(t('No running device or active user for the load test.'));
    } else {
      e = this.queue.shift();
      if (!e) return this.finish();
    }

    const device = this.devices.getById(e.deviceId);
    if (!device) return true;
    const attempt = this.attendance.punch({
      device,
      userId: e.userId,
      mode: VERIFY_MODES.find((m) => m.key === e.modeKey) ?? VERIFY_MODES[0],
      outcome: e.outcome,
      punchState: e.punchState,
      at: e.at,
      source: 'scenario'
    });
    this._feed.set([attempt, ...this._feed()].slice(0, 12));
    this._run.set({
      ...r,
      done: r.done + 1,
      matched: r.matched + (attempt.result === 'Match' ? 1 : 0),
      failed: r.failed + (attempt.result === 'Match' ? 0 : 1)
    });
    return true;
  }

  private finish(reason?: string): false {
    clearInterval(this.timer);
    const r = this._run();
    if (r) {
      this._run.set({ ...r, status: 'finished', finishedAt: new Date().toISOString() });
      this.activity.add(reason ?? t('Scenario finished: {name} — {matched} matched, {failed} failed', { name: t(r.name), matched: r.matched, failed: r.failed }), reason ? 'warning' : 'success');
    }
    return false;
  }

  private loadEvent(cfg: ScenarioConfig): ScenarioEvent | undefined {
    const devices = this.devices.devices().filter((d) => cfg.deviceIds.includes(d.id) && d.status === 'Running');
    let people = this.users.users().filter((u) => u.active);
    if (cfg.employees > 0) people = people.slice(0, cfg.employees);
    if (!devices.length || !people.length) return undefined;
    const u = pick(people);
    return { deviceId: pick(devices).id, userId: u.userId, modeKey: this.modeFor(u), outcome: 'Auto', punchState: 'Auto' };
  }

  /** A verification mode the employee is enrolled for. */
  private modeFor(u: SimUser): string {
    const have = enrolledFactors(u);
    const ok = VERIFY_MODES.filter((m) => m.factors.length === 1 && have.includes(m.factors[0]));
    return (ok.length ? pick(ok) : VERIFY_MODES[0]).key;
  }

  private prepareDevices(ids: string[]): void {
    for (const d of this.devices.devices().filter((x) => ids.includes(x.id))) {
      if (d.status === 'Stopped') this.fleet.powerOn(d);
      if (d.network === 'Lost') this.fleet.toggleNetwork(this.devices.getById(d.id)!);
    }
  }
}
