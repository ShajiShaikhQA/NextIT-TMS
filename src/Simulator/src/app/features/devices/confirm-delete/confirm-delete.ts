import { Component, inject } from '@angular/core';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';

@Component({
  selector: 'app-confirm-delete',
  imports: [TranslatePipe],
  template: `
    <div class="modal-header">
      <h5 class="modal-title">{{ 'Delete device' | t }}</h5>
      <button type="button" class="btn-close" [attr.aria-label]="'Close' | t" (click)="modal.dismiss()"></button>
    </div>
    <div class="modal-body">
      {{ 'Delete {name} ({serial})? Its buffered logs are deleted too. This cannot be undone.' | t: { name: name, serial: serial } }}
    </div>
    <div class="modal-footer">
      <button type="button" class="btn btn-light" (click)="modal.dismiss()">{{ 'Cancel' | t }}</button>
      <button type="button" class="btn btn-danger" (click)="modal.close(true)">{{ 'Delete' | t }}</button>
    </div>
  `
})
export class ConfirmDelete {
  protected readonly modal = inject(NgbActiveModal);
  // Set by the opener via modalRef.componentInstance.
  name = '';
  serial = '';
}
