import { Component, inject } from '@angular/core';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';
import { DeviceTerminal } from './device-terminal';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';

/** Fleet Control popup: the device UI plus all device operations. */
@Component({
  selector: 'app-device-dialog',
  imports: [DeviceTerminal, TranslatePipe],
  template: `
    <div class="modal-header border-0 pb-0" style="background: #e6e7ee">
      <h5 class="modal-title">{{ 'Device' | t }}</h5>
      <button type="button" class="btn-close" [attr.aria-label]="'Close' | t" (click)="modal.dismiss()"></button>
    </div>
    <div class="modal-body p-0" style="background: #e6e7ee">
      <app-device-terminal [deviceId]="deviceId" [admin]="true" />
    </div>
  `
})
export class DeviceDialog {
  protected readonly modal = inject(NgbActiveModal);
  /** Set by the opener via modalRef.componentInstance. */
  deviceId = '';
}
