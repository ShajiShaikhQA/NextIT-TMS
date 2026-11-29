import { Component, OnInit, inject } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';

import { FACTORS, Factor, SimUser } from 'src/app/core/models/user';
import { UserStore } from 'src/app/core/services/user-store.service';

const BIOMETRICS: Factor[] = FACTORS.filter((f) => f !== 'Card' && f !== 'Password');

@Component({
  selector: 'app-user-form',
  imports: [ReactiveFormsModule],
  templateUrl: './user-form.html'
})
export class UserForm implements OnInit {
  protected readonly modal = inject(NgbActiveModal);
  private readonly store = inject(UserStore);
  private readonly fb = inject(FormBuilder);

  /** Set by the opener via modalRef.componentInstance; empty for "Add user". */
  user?: SimUser;

  protected readonly biometrics = BIOMETRICS;
  protected submitted = false;

  protected readonly form = this.fb.nonNullable.group({
    userId: ['', [Validators.required, Validators.pattern(/^\d{1,9}$/), (c: AbstractControl): ValidationErrors | null =>
      c.value && this.store.isUserIdTaken(c.value, this.user?.id) ? { taken: true } : null]],
    name: ['', [Validators.required, Validators.maxLength(60)]],
    cardNumber: ['', [Validators.pattern(/^\d{0,20}$/)]],
    password: ['', [Validators.pattern(/^\d{0,8}$/)]],
    validUntil: [''],
    Fingerprint: [false],
    Face: [false],
    Palm: [false],
    Iris: [false]
  });

  ngOnInit(): void {
    if (this.user) {
      const u = this.user;
      this.form.patchValue({
        ...u,
        Fingerprint: u.biometrics.includes('Fingerprint'),
        Face: u.biometrics.includes('Face'),
        Palm: u.biometrics.includes('Palm'),
        Iris: u.biometrics.includes('Iris')
      });
    }
  }

  protected invalid(name: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[name];
    return c.invalid && (c.touched || this.submitted);
  }

  protected save(): void {
    this.submitted = true;
    if (this.form.invalid) return;
    const v = this.form.getRawValue();
    const input = {
      userId: v.userId,
      name: v.name,
      cardNumber: v.cardNumber,
      password: v.password,
      validUntil: v.validUntil,
      biometrics: BIOMETRICS.filter((b) => v[b as 'Fingerprint' | 'Face' | 'Palm' | 'Iris'])
    };
    if (this.user) this.store.update(this.user.id, input);
    else this.store.create(input);
    this.modal.close(true);
  }
}
