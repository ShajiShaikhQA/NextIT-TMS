import { Component, inject } from '@angular/core';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';

@Component({
  selector: 'app-confirm-delete',
  template: `
    <div class="modal-header">
      <h5 class="modal-title">Delete device</h5>
      <button type="button" class="btn-close" aria-label="Close" (click)="modal.dismiss()"></button>
    </div>
    <div class="modal-body">
      Delete <strong>{{ name }}</strong> (<code>{{ serial }}</code>)? Its buffered logs are deleted too. This can't be undone.
    </div>
    <div class="modal-footer">
      <button type="button" class="btn btn-light" (click)="modal.dismiss()">Cancel</button>
      <button type="button" class="btn btn-danger" (click)="modal.close(true)">Delete</button>
    </div>
  `
})
export class ConfirmDelete {
  protected readonly modal = inject(NgbActiveModal);
  // Set by the opener via modalRef.componentInstance.
  name = '';
  serial = '';
}
