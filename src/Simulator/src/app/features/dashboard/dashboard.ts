import { Component, computed, inject } from '@angular/core';
import { SharedModule } from 'src/app/theme/shared/shared.module';
import { DeviceStore } from 'src/app/core/services/device-store.service';

interface StatCard {
  title: string;
  value: string;
  icon: string;
  background: string;
  text: string;
}

@Component({
  selector: 'app-dashboard',
  imports: [SharedModule],
  templateUrl: './dashboard.html'
})
export class Dashboard {
  private readonly store = inject(DeviceStore);

  // Punches and alerts are wired up in later versions (verification v0.4.0, access control v0.7.0).
  protected readonly cards = computed<StatCard[]>(() => [
    { title: 'Virtual devices', value: String(this.store.count()), icon: 'icon-tablet', background: 'bg-c-blue', text: 'Created in this browser' },
    { title: 'Online', value: String(this.store.runningCount()), icon: 'icon-wifi', background: 'bg-c-green', text: 'Sending heartbeats' },
    { title: 'Punches today', value: '0', icon: 'icon-clock', background: 'bg-c-yellow', text: 'All devices' },
    { title: 'Alerts', value: '0', icon: 'icon-alert-triangle', background: 'bg-c-red', text: 'Door forced, duress, buffer full' }
  ]);

  protected readonly bufferedLogs = this.store.bufferedLogs;
}
