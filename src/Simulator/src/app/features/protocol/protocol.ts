import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { SharedModule } from 'src/app/theme/shared/shared.module';
import { STATE_BADGE, VirtualDevice, deviceState } from 'src/app/core/models/device';
import { ProtocolSettings, TrafficEntry, newSession } from 'src/app/core/models/protocol';
import { timeAgo } from 'src/app/core/models/time-ago';
import { AdmsTransport } from 'src/app/core/services/adms-transport.service';
import { AttendanceService } from 'src/app/core/services/attendance.service';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { ProtocolSettingsStore } from 'src/app/core/services/protocol-settings.service';
import { PushService } from 'src/app/core/services/push.service';
import { t } from 'src/app/core/i18n/i18n';

@Component({
  selector: 'app-protocol',
  imports: [SharedModule, FormsModule, RouterLink],
  templateUrl: './protocol.html'
})
export class Protocol {
  protected readonly devices = inject(DeviceStore);
  protected readonly push = inject(PushService);
  protected readonly transport = inject(AdmsTransport);
  protected readonly settingsStore = inject(ProtocolSettingsStore);
  private readonly attendance = inject(AttendanceService);

  protected readonly stateBadge = STATE_BADGE;
  protected readonly state = deviceState;
  protected readonly settings = this.settingsStore.settings;

  protected readonly now = signal(Date.now());
  protected readonly testResult = signal('');
  protected readonly testOk = signal(false);
  protected readonly testing = signal(false);
  protected readonly expanded = signal<string | null>(null);
  protected readonly kindFilter = signal<'' | TrafficEntry['kind']>('');
  protected readonly urlDraft = signal(this.settings().serverUrl);

  protected readonly pushDevices = computed(() => this.devices.devices().filter((d) => d.protocol === 'Push'));
  protected readonly pullCount = computed(() => this.devices.devices().filter((d) => d.protocol === 'Pull').length);
  protected readonly traffic = computed(() => {
    const k = this.kindFilter();
    return this.transport.traffic().filter((t) => !k || t.kind === k);
  });

  constructor() {
    const timer = setInterval(() => this.now.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  protected set<K extends keyof ProtocolSettings>(key: K, value: ProtocolSettings[K]): void {
    this.settingsStore.update({ [key]: value } as Partial<ProtocolSettings>);
  }

  protected saveUrl(): void {
    this.set('serverUrl', this.urlDraft());
    this.urlDraft.set(this.settings().serverUrl);
  }

  protected async test(): Promise<void> {
    this.saveUrl();
    this.testing.set(true);
    const r = await this.push.testConnection();
    this.testOk.set(r.ok);
    this.testResult.set(r.text);
    this.testing.set(false);
  }

  protected session(d: VirtualDevice) {
    return this.push.sessions()[d.id] ?? newSession();
  }

  /** Why a Push device has no session. */
  protected reason(d: VirtualDevice): string {
    if (!this.settings().enabled) return t('Push is disabled above');
    switch (deviceState(d)) {
      case 'Stopped':
        return t('Device stopped — start it in Fleet Control');
      case 'Rebooting':
        return t('Rebooting…');
      case 'Offline':
        return t('Network lost — restore it in Fleet Control');
      default:
        return this.session(d).lastError ? t('Retrying after error') : t('Connecting…');
    }
  }

  protected queued(d: VirtualDevice): number {
    return this.attendance.pendingLogs(d.id).length;
  }

  protected ago(iso?: string): string {
    return timeAgo(iso, this.now());
  }

  protected toggle(id: string): void {
    this.expanded.set(this.expanded() === id ? null : id);
  }
}
