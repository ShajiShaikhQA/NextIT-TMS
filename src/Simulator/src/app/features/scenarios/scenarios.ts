import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { SharedModule } from 'src/app/theme/shared/shared.module';
import { STATE_BADGE, deviceState } from 'src/app/core/models/device';
import { SCENARIOS, ScenarioConfig, ScenarioType } from 'src/app/core/models/scenario';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { ScenarioService } from 'src/app/core/services/scenario.service';
import { UserStore } from 'src/app/core/services/user-store.service';

@Component({
  selector: 'app-scenarios',
  imports: [SharedModule, FormsModule, RouterLink],
  templateUrl: './scenarios.html'
})
export class Scenarios {
  protected readonly devices = inject(DeviceStore);
  protected readonly users = inject(UserStore);
  protected readonly scenarios = inject(ScenarioService);

  protected readonly list = SCENARIOS;
  protected readonly stateBadge = STATE_BADGE;
  protected readonly state = deviceState;
  protected readonly speeds = [
    { value: 1, label: '1 / s' },
    { value: 5, label: '5 / s' },
    { value: 20, label: '20 / s' },
    { value: 100, label: '100 / s' },
    { value: 0, label: 'Max' }
  ];

  protected readonly error = signal('');
  protected readonly cfg = signal<ScenarioConfig>({
    type: 'full-day',
    date: new Date(Date.now() - new Date().getTimezoneOffset() * 60000).toISOString().slice(0, 10),
    deviceIds: this.devices
      .devices()
      .filter((d) => d.type === 'Attendance')
      .map((d) => d.id),
    employees: 0,
    shiftStart: '08:00',
    percent: 20,
    speed: 20,
    loadRate: 10,
    loadSeconds: 30,
    autoStart: true
  });

  protected readonly info = computed(() => SCENARIOS.find((s) => s.type === this.cfg().type)!);
  protected readonly preview = computed(() => {
    const c = this.cfg();
    if (c.type === 'load') return { count: c.loadRate * c.loadSeconds, warning: '' };
    const p = this.scenarios.plan(c);
    return { count: p.events.length, warning: p.warning ?? '' };
  });
  protected readonly progress = computed(() => {
    const r = this.scenarios.run();
    return r && r.total ? Math.round((r.done / r.total) * 100) : 0;
  });
  protected readonly usesPercent = computed(() => !['full-day', 'night-shift', 'load'].includes(this.cfg().type));
  protected readonly percentLabel = computed(
    () =>
      ({
        'morning-rush': 'Failed first scan',
        'late-arrivals': 'Late employees',
        'missed-punches': 'Employees missing a punch',
        duplicates: 'Employees punching twice',
        failures: 'Failed scans before success'
      })[this.cfg().type as string] ?? '%'
  );

  protected patch(changes: Partial<ScenarioConfig>): void {
    this.cfg.set({ ...this.cfg(), ...changes });
    this.error.set('');
  }

  protected pickType(type: ScenarioType): void {
    this.patch({ type });
  }

  protected toggleDevice(id: string): void {
    const ids = new Set(this.cfg().deviceIds);
    if (ids.has(id)) ids.delete(id);
    else ids.add(id);
    this.patch({ deviceIds: [...ids] });
  }

  protected allDevices(on: boolean): void {
    this.patch({ deviceIds: on ? this.devices.devices().map((d) => d.id) : [] });
  }

  protected start(): void {
    this.error.set(this.scenarios.start(this.cfg()) ?? '');
  }

  protected resultClass(r: string): string {
    return r === 'Match' ? 'bg-success' : r === 'Device Off' || r === 'Buffer Full' ? 'bg-secondary' : 'bg-danger';
  }
}
