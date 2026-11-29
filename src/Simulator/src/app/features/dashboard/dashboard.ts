import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SharedModule } from 'src/app/theme/shared/shared.module';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { ActivityLog } from 'src/app/core/services/activity-log.service';

interface StatCard {
  title: string;
  value: string;
  icon: string;
  background: string;
  text: string;
}

@Component({
  selector: 'app-dashboard',
  imports: [SharedModule, RouterLink],
  templateUrl: './dashboard.html'
})
export class Dashboard {
  private readonly store = inject(DeviceStore);

  private readonly activity = inject(ActivityLog);

  // Punches arrive with Verification (v0.4.0).
  protected readonly cards = computed<StatCard[]>(() => [
    { title: 'Virtual devices', value: String(this.store.count()), icon: 'icon-tablet', background: 'bg-c-blue', text: 'Created in this browser' },
    { title: 'Online', value: String(this.store.onlineCount()), icon: 'icon-wifi', background: 'bg-c-green', text: 'Sending heartbeats' },
    { title: 'Punches today', value: '0', icon: 'icon-clock', background: 'bg-c-yellow', text: 'All devices' },
    { title: 'Alerts', value: String(this.store.offlineCount() + this.store.bufferFullCount()), icon: 'icon-alert-triangle', background: 'bg-c-red', text: 'Network lost or buffer full' }
  ]);

  protected readonly bufferedLogs = this.store.bufferedLogs;
  protected readonly recent = computed(() => this.activity.entries().slice(0, 8));
}
