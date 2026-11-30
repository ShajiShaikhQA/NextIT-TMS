import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SharedModule } from 'src/app/theme/shared/shared.module';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { ActivityLog } from 'src/app/core/services/activity-log.service';
import { AttendanceService } from 'src/app/core/services/attendance.service';
import { PushService } from 'src/app/core/services/push.service';
import { AccessService } from 'src/app/core/services/access.service';
import { ProtocolSettingsStore } from 'src/app/core/services/protocol-settings.service';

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

  private readonly attendance = inject(AttendanceService);
  private readonly access = inject(AccessService);

  protected readonly cards = computed<StatCard[]>(() => [
    { title: 'Virtual devices', value: String(this.store.count()), icon: 'icon-tablet', background: 'bg-c-blue', text: 'Created in this browser' },
    { title: 'Online', value: String(this.store.onlineCount()), icon: 'icon-wifi', background: 'bg-c-green', text: 'Sending heartbeats' },
    { title: 'Punches today', value: String(this.attendance.punchesToday()), icon: 'icon-clock', background: 'bg-c-yellow', text: 'All devices' },
    { title: 'Alerts', value: String(this.store.offlineCount() + this.store.bufferFullCount() + this.access.activeAlarms().length), icon: 'icon-alert-triangle', background: 'bg-c-red', text: 'Network lost, buffer full, door alarms' }
  ]);

  protected readonly bufferedLogs = this.store.bufferedLogs;
  protected readonly queuedLogs = this.attendance.queuedTotal;

  private readonly push = inject(PushService);
  protected readonly protocol = inject(ProtocolSettingsStore).settings;
  protected readonly connected = computed(() => Object.values(this.push.sessions()).filter((s) => s.handshakeDone).length);
  protected readonly recent = computed(() => this.activity.entries().slice(0, 8));
}
