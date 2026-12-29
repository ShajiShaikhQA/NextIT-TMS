import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NgbModal } from '@ng-bootstrap/ng-bootstrap';

import { SharedModule } from 'src/app/theme/shared/shared.module';
import { AccessGroup, AccessTimeZone, Door, DoorMode, WEEKDAYS } from 'src/app/core/models/access';
import { STATE_BADGE, VirtualDevice, deviceState } from 'src/app/core/models/device';
import { AccessService } from 'src/app/core/services/access.service';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { GroupForm } from './group-form/group-form';
import { DeviceForm } from '../devices/device-form/device-form';
import { ConfirmDelete } from '../devices/confirm-delete/confirm-delete';
import { t } from 'src/app/core/i18n/i18n';

type Tab = 'doors' | 'groups' | 'zones' | 'events';

@Component({
  selector: 'app-access-control',
  imports: [SharedModule, FormsModule, RouterLink],
  templateUrl: './access-control.html'
})
export class AccessControl {
  protected readonly access = inject(AccessService);
  protected readonly devices = inject(DeviceStore);
  private readonly modals = inject(NgbModal);

  protected readonly weekdays = WEEKDAYS;
  protected readonly modes: DoorMode[] = ['Normal', 'Locked down', 'Emergency open'];
  protected readonly stateBadge = STATE_BADGE;
  protected readonly devState = deviceState;

  protected readonly tab = signal<Tab>('doors');
  protected readonly now = signal(Date.now());
  protected readonly editingTz = signal<AccessTimeZone | null>(null);
  protected readonly tzError = signal('');
  protected readonly newHoliday = signal({ date: '', name: '' });
  protected readonly eventLimit = signal(50);

  protected readonly accessDevices = computed(() => this.devices.devices().filter((d) => d.type === 'Access'));
  protected readonly events = computed(() => this.access.state().events.slice(0, this.eventLimit()));

  constructor() {
    this.access.syncDoors();
    const timer = setInterval(() => this.now.set(Date.now()), 500);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  /** Devices are edited and deleted in one place (the Devices list); these open the same dialogs. */
  protected editDevice(d: VirtualDevice): void {
    const ref = this.modals.open(DeviceForm, { size: 'lg', backdrop: 'static' });
    ref.componentInstance.device = d;
  }

  protected deleteDevice(d: VirtualDevice): void {
    const ref = this.modals.open(ConfirmDelete);
    ref.componentInstance.name = d.name;
    ref.componentInstance.serial = d.serialNumber;
    ref.result.then(
      (ok) => {
        if (!ok) return;
        this.devices.remove(d.id);
        this.access.syncDoors();
      },
      () => undefined
    );
  }

  protected doorsOf(d: VirtualDevice): Door[] {
    return this.access.doors().filter((x) => x.deviceId === d.id);
  }

  protected unlockedFor(door: Door): number {
    return door.unlockedUntil ? Math.max(0, Math.ceil((Date.parse(door.unlockedUntil) - this.now()) / 1000)) : 0;
  }

  protected openFor(door: Door): number {
    return door.openedAt ? Math.floor((this.now() - Date.parse(door.openedAt)) / 1000) : 0;
  }

  protected doorAlarm(door: Door): boolean {
    return this.access.activeAlarms().some((a) => a.doorId === door.id && (a.alarm === 'Door forced open' || a.alarm === 'Door held open'));
  }

  // ---- groups ----
  protected editGroup(g?: AccessGroup): void {
    const ref = this.modals.open(GroupForm, { size: 'lg', backdrop: 'static' });
    ref.componentInstance.group = g;
  }

  protected tzName(id: string): string {
    return this.access.state().timeZones.find((t) => t.id === id)?.name ?? '—';
  }

  protected doorNames(g: AccessGroup): string {
    if (g.allDoors) return t('All doors');
    const names = this.access.doors().filter((d) => g.doorIds.includes(d.id)).map((d) => d.name);
    return names.length ? names.join(', ') : t('No doors');
  }

  // ---- time zones ----
  protected newTz(): void {
    this.editingTz.set({ id: '', name: t('New time zone'), days: Array.from({ length: 7 }, () => ({ from: '08:00', to: '17:00' })), holidaysApply: true });
  }

  protected editTz(tz: AccessTimeZone): void {
    this.editingTz.set({ ...tz, days: tz.days.map((d) => ({ ...d })) });
  }

  protected setDay(i: number, key: 'from' | 'to', value: string): void {
    const tz = this.editingTz()!;
    const days = tz.days.map((d, n) => (n === i ? { ...d, [key]: value } : d));
    this.editingTz.set({ ...tz, days });
  }

  protected saveTz(): void {
    const tz = this.editingTz()!;
    this.access.saveTimeZone({ ...tz, id: tz.id || crypto.randomUUID(), name: tz.name.trim() || t('Time zone') });
    this.editingTz.set(null);
  }

  protected removeTz(tz: AccessTimeZone): void {
    this.tzError.set(this.access.removeTimeZone(tz.id) ? '' : t('"{name}" is used by an access group.', { name: tz.name }));
  }

  protected daySummary(tz: AccessTimeZone): string {
    return tz.days.map((d, i) => `${t(WEEKDAYS[i])} ${d.from && d.to ? d.from + '–' + d.to : t('closed')}`).join(' · ');
  }

  protected addHoliday(): void {
    const h = this.newHoliday();
    if (!h.date) return;
    this.access.addHoliday({ date: h.date, name: h.name.trim() || t('Holiday') });
    this.newHoliday.set({ date: '', name: '' });
  }
}
