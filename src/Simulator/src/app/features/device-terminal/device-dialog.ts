import { Component, inject } from '@angular/core';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';
import { DeviceTerminal } from './device-terminal';

/** Fleet Control popup: the device UI plus all device operations. */
@Component({
  selector: 'app-device-dialog',
  imports: [DeviceTerminal],
  template: `
    <div class="modal-header border-0 pb-0" style="background: #e6e7ee">
      <h5 class="modal-title">Device</h5>
      <button type="button" class="btn-close" aria-label="Close" (click)="modal.dismiss()"></button>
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
