import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

interface NavItem { path: string; label: string; icon: string; }

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  protected readonly version = '0.1.0';

  protected readonly nav: NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: '📊' },
    { path: '/devices', label: 'Devices', icon: '📟' },
    { path: '/fleet', label: 'Fleet Control', icon: '🎛️' },
    { path: '/verification', label: 'Verification', icon: '🖐️' },
    { path: '/scenarios', label: 'Scenarios', icon: '🧪' },
    { path: '/access-control', label: 'Access Control', icon: '🚪' },
    { path: '/protocol', label: 'Protocol', icon: '🔌' },
  ];
}