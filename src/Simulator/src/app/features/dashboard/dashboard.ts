import { Component } from '@angular/core';
import { SharedModule } from 'src/app/theme/shared/shared.module';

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
  // Static for now; wired to the device store in simulator-v0.2.0.
  protected readonly cards: StatCard[] = [
    { title: 'Virtual devices', value: '0', icon: 'icon-tablet', background: 'bg-c-blue', text: 'Created in this browser' },
    { title: 'Online', value: '0', icon: 'icon-wifi', background: 'bg-c-green', text: 'Sending heartbeats' },
    { title: 'Punches today', value: '0', icon: 'icon-clock', background: 'bg-c-yellow', text: 'All devices' },
    { title: 'Alerts', value: '0', icon: 'icon-alert-triangle', background: 'bg-c-red', text: 'Door forced, duress, buffer full' }
  ];
}
