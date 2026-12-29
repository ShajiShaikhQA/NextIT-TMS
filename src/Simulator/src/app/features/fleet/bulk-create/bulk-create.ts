import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';

import { DEVICE_KINDS, DEVICE_MODELS, DeviceInput, DeviceKind, DeviceType, TIME_ZONES, splitKind } from 'src/app/core/models/device';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { FleetService } from 'src/app/core/services/fleet.service';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';

const IP_PATTERN = /^((25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(25[0-5]|2[0-4]\d|1?\d?\d)$/;

/** Create many devices at once: "Gate 01", "Gate 02", … with consecutive IP addresses. */
@Component({
  selector: 'app-bulk-create',
  imports: [ReactiveFormsModule, TranslatePipe],
  templateUrl: './bulk-create.html'
})
export class BulkCreate {
  protected readonly modal = inject(NgbActiveModal);
  private readonly store = inject(DeviceStore);
  private readonly fleet = inject(FleetService);
  private readonly fb = inject(FormBuilder);

  protected readonly timeZones = TIME_ZONES;
  protected submitted = false;

  protected readonly form = this.fb.nonNullable.group({
    count: [10, [Validators.required, Validators.min(1), Validators.max(200)]],
    namePrefix: ['Gate', [Validators.required, Validators.maxLength(40)]],
    location: [''],
    kind: ['In' as DeviceKind],
    type: ['Attendance' as DeviceType],
    model: [DEVICE_MODELS.Attendance[0]],
    direction: ['In' as DeviceInput['direction']],
    protocol: ['Push' as DeviceInput['protocol']],
    startIp: ['192.168.10.1', [Validators.pattern(IP_PATTERN)]],
    timeZone: ['Asia/Qatar'],
    bufferCapacity: [100000, [Validators.required, Validators.min(100), Validators.max(1000000)]],
    startAfterCreate: [true]
  });

  protected readonly kinds = DEVICE_KINDS;

  constructor() {
    this.form.controls.kind.valueChanges.subscribe((kind) => {
      // Door readers start as In and out when a device becomes Access Control.
      const wasAccess = this.form.controls.type.value === 'Access';
      const { type, direction } = splitKind(kind, kind === 'Access' && wasAccess ? this.form.controls.direction.value : 'InOut');
      this.form.patchValue({ type, direction });
    });
    this.form.controls.type.valueChanges.subscribe((t) => this.form.controls.model.setValue(DEVICE_MODELS[t][0]));
  }

  get models(): string[] {
    return DEVICE_MODELS[this.form.controls.type.value];
  }

  /** First and last name, for the preview line. */
  get preview(): string {
    const { count, namePrefix } = this.form.getRawValue();
    const n = Math.max(1, Math.min(200, Number(count) || 1));
    return n === 1 ? this.name(namePrefix, 1, n) : `${this.name(namePrefix, 1, n)} … ${this.name(namePrefix, n, n)}`;
  }

  protected invalid(name: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[name];
    return c.invalid && (c.touched || this.submitted);
  }

  protected create(): void {
    this.submitted = true;
    if (this.form.invalid) return;
    const v = this.form.getRawValue();
    const count = Number(v.count);
    const ipBase = v.startIp ? v.startIp.split('.').map(Number) : null;

    const inputs: DeviceInput[] = Array.from({ length: count }, (_, i) => ({
      serialNumber: this.store.generateSerial(),
      name: this.name(v.namePrefix, i + 1, count),
      location: v.location,
      type: v.type,
      direction: v.direction,
      model: v.model,
      firmware: 'Ver 6.60',
      protocol: v.protocol,
      ipAddress: ipBase ? this.ip(ipBase, i) : '',
      timeZone: v.timeZone,
      clockOffsetSeconds: 0,
      bufferCapacity: Number(v.bufferCapacity)
    }));

    // generateSerial checks the store, so make sure serials are unique within this batch too.
    const seen = new Set<string>();
    for (const input of inputs) {
      while (seen.has(input.serialNumber)) input.serialNumber = this.store.generateSerial();
      seen.add(input.serialNumber);
    }

    const created = this.store.createMany(inputs);
    if (v.startAfterCreate) this.fleet.powerOnMany(created.map((d) => d.id));
    this.modal.close(created.length);
  }

  private name(prefix: string, i: number, total: number): string {
    return `${prefix.trim()} ${String(i).padStart(String(total).length < 2 ? 2 : String(total).length, '0')}`;
  }

  /** Add i to the last octet, carrying into the third octet. */
  private ip(base: number[], i: number): string {
    const n = base[2] * 256 + base[3] + i;
    return `${base[0]}.${base[1]}.${Math.floor(n / 256) % 256}.${n % 256}`;
  }
}
