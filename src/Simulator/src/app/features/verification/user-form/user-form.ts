import { Component, ElementRef, OnDestroy, OnInit, inject, signal, viewChild } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { NgbActiveModal } from '@ng-bootstrap/ng-bootstrap';

import { generateAvatar, toJpeg } from 'src/app/core/models/avatar';
import { FACTORS, Factor, SimUser } from 'src/app/core/models/user';
import { UserStore } from 'src/app/core/services/user-store.service';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';
import { t } from 'src/app/core/i18n/i18n';

const BIOMETRICS: Factor[] = FACTORS.filter((f) => f !== 'Card' && f !== 'Password');

@Component({
  selector: 'app-user-form',
  imports: [ReactiveFormsModule, TranslatePipe],
  templateUrl: './user-form.html',
  styles: [
    `
      .user-photo {
        width: 96px;
        height: 96px;
        border-radius: 50%;
        object-fit: cover;
        background: #f3f4f6;
      }
    `
  ]
})
export class UserForm implements OnInit, OnDestroy {
  protected readonly modal = inject(NgbActiveModal);
  private readonly store = inject(UserStore);
  private readonly fb = inject(FormBuilder);

  /** Set by the opener via modalRef.componentInstance; empty for "Add user". */
  user?: SimUser;

  protected readonly biometrics = BIOMETRICS;
  protected submitted = false;

  // ---- photo ----
  protected readonly photo = signal('');
  protected readonly cameraOn = signal(false);
  protected readonly photoError = signal('');
  private readonly video = viewChild<ElementRef<HTMLVideoElement>>('video');
  private stream?: MediaStream;

  protected readonly form = this.fb.nonNullable.group({
    userId: ['', [Validators.required, Validators.pattern(/^\d{1,9}$/), (c: AbstractControl): ValidationErrors | null =>
      c.value && this.store.isUserIdTaken(c.value, this.user?.id) ? { taken: true } : null]],
    name: ['', [Validators.required, Validators.maxLength(60)]],
    cardNumber: ['', [Validators.pattern(/^\d{0,20}$/)]],
    password: ['', [Validators.pattern(/^\d{0,8}$/)]],
    validUntil: [''],
    active: [true],
    Fingerprint: [false],
    Face: [false],
    Palm: [false],
    Iris: [false]
  });

  ngOnInit(): void {
    this.photo.set(this.user?.photo ?? generateAvatar(crypto.randomUUID()));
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

  ngOnDestroy(): void {
    this.stopCamera();
  }

  protected newAvatar(): void {
    this.photo.set(generateAvatar(crypto.randomUUID()));
  }

  protected async upload(event: Event): Promise<void> {
    const file = (event.target as HTMLInputElement).files?.[0];
    if (!file) return;
    this.photoError.set('');
    const reader = new FileReader();
    reader.onload = async () => {
      try {
        this.photo.set(await toJpeg(reader.result as string));
      } catch {
        this.photoError.set(t('That file could not be read as an image.'));
      }
    };
    reader.readAsDataURL(file);
  }

  protected async startCamera(): Promise<void> {
    this.photoError.set('');
    try {
      this.stream = await navigator.mediaDevices.getUserMedia({ video: { width: 480, height: 480 }, audio: false });
      this.cameraOn.set(true);
      // wait for the <video> to render
      setTimeout(() => {
        const v = this.video()?.nativeElement;
        if (v && this.stream) {
          v.srcObject = this.stream;
          v.play();
        }
      });
    } catch {
      this.photoError.set(t('Camera not available or permission denied.'));
    }
  }

  protected async capture(): Promise<void> {
    const v = this.video()?.nativeElement;
    if (!v) return;
    const canvas = document.createElement('canvas');
    canvas.width = v.videoWidth;
    canvas.height = v.videoHeight;
    canvas.getContext('2d')?.drawImage(v, 0, 0);
    this.photo.set(await toJpeg(canvas.toDataURL('image/png')));
    this.stopCamera();
  }

  protected stopCamera(): void {
    this.stream?.getTracks().forEach((t) => t.stop());
    this.stream = undefined;
    this.cameraOn.set(false);
  }

  protected close(): void {
    this.stopCamera();
    this.modal.dismiss();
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
      active: v.active,
      photo: this.photo(),
      biometrics: BIOMETRICS.filter((b) => v[b as 'Fingerprint' | 'Face' | 'Palm' | 'Iris'])
    };
    if (this.user) this.store.update(this.user.id, input);
    else this.store.create(input);
    this.stopCamera();
    this.modal.close(true);
  }
}
