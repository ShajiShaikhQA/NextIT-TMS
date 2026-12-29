import { Component, OnInit, inject } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, ValidatorFn, Validators } from '@angular/forms';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';

import { DEVICE_KINDS, DEVICE_MODELS, DeviceInput, DeviceKind, DeviceType, TIME_ZONES, VirtualDevice, kindOf, splitKind } from 'src/app/core/models/device';
import { DeviceStore } from 'src/app/core/services/device-store.service';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';

const IP_PATTERN = /^((25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(25[0-5]|2[0-4]\d|1?\d?\d)$/;

/** Create / edit form, shown in a modal. Closes with the saved device. */
@Component({
  selector: 'app-device-form',
  imports: [ReactiveFormsModule, TranslatePipe],
  templateUrl: './device-form.html'
})
export class DeviceForm implements OnInit {
  protected readonly modal = inject(NgbActiveModal);
  private readonly store = inject(DeviceStore);
  private readonly fb = inject(FormBuilder);

  /** Device to edit; set by the opener via modalRef.componentInstance. Empty for "Add device". */
  device?: VirtualDevice;

  protected readonly timeZones = TIME_ZONES;
  protected readonly kinds = DEVICE_KINDS;
  protected submitted = false;

  protected readonly form = this.fb.nonNullable.group({
    serialNumber: ['', [Validators.required, Validators.pattern(/^[A-Za-z0-9]{6,20}$/), this.uniqueSerial()]],
    name: ['', [Validators.required, Validators.maxLength(50)]],
    location: ['', [Validators.maxLength(80)]],
    kind: ['In' as DeviceKind, Validators.required],
    type: ['Attendance' as DeviceType, Validators.required],
    direction: ['In' as DeviceInput['direction'], Validators.required],
    model: [DEVICE_MODELS.Attendance[0], Validators.required],
    firmware: ['Ver 6.60', [Validators.maxLength(30)]],
    protocol: ['Push' as DeviceInput['protocol'], Validators.required],
    ipAddress: ['', [Validators.pattern(IP_PATTERN)]],
    timeZone: ['Asia/Qatar', Validators.required],
    clockOffsetSeconds: [0, [Validators.required, Validators.min(-86400), Validators.max(86400)]],
    bufferCapacity: [100000, [Validators.required, Validators.min(100), Validators.max(1000000)]]
  });

  get isEdit(): boolean {
    return !!this.device;
  }

  get models(): string[] {
    return DEVICE_MODELS[this.form.controls.type.value];
  }

  ngOnInit(): void {
    const d = this.device;
    if (d) {
      this.form.patchValue({ ...d, kind: kindOf(d) });
    } else {
      this.form.controls.serialNumber.setValue(this.store.generateSerial());
    }

    // The device type sets the stored type and direction (Access Control keeps its door readers).
    this.form.controls.kind.valueChanges.subscribe((kind) => {
      // Door readers start as In and out when a device becomes Access Control.
      const wasAccess = this.form.controls.type.value === 'Access';
      const { type, direction } = splitKind(kind, kind === 'Access' && wasAccess ? this.form.controls.direction.value : 'InOut');
      this.form.patchValue({ type, direction });
    });
    // Keep the model list in step with the device type.
    this.form.controls.type.valueChanges.subscribe((type) => {
      if (!DEVICE_MODELS[type].includes(this.form.controls.model.value)) {
        this.form.controls.model.setValue(DEVICE_MODELS[type][0]);
      }
    });
  }

  protected newSerial(): void {
    this.form.controls.serialNumber.setValue(this.store.generateSerial());
  }

  protected invalid(name: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[name];
    return c.invalid && (c.touched || this.submitted);
  }

  protected save(): void {
    this.submitted = true;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    // "kind" is only the picker; the device stores type + direction.
    const { kind: _kind, ...value } = this.form.getRawValue();
    const d = this.device;
    if (d) {
      this.store.update(d.id, value);
      this.modal.close(this.store.getById(d.id));
    } else {
      this.modal.close(this.store.create(value));
    }
  }

  private uniqueSerial(): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null =>
      control.value && this.store.isSerialTaken(control.value, this.device?.id) ? { taken: true } : null;
  }
}
