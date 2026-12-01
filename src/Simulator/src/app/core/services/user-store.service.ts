import { Injectable, computed, inject, signal } from '@angular/core';
import { generateAvatar } from '../models/avatar';
import { randomUsers } from '../models/random-users';
import { SimUser, SimUserInput } from '../models/user';
import { StorageHealth } from './storage-health.service';

const STORAGE_KEY = 'nextit.simulator.users.v1';

/** Employees enrolled on the simulated devices (shared by all devices in Phase 1). */
@Injectable({ providedIn: 'root' })
export class UserStore {
  private readonly storage = inject(StorageHealth);
  private readonly _users = signal<SimUser[]>(this.load());
  readonly users = this._users.asReadonly();
  readonly count = computed(() => this._users().length);
  readonly activeCount = computed(() => this._users().filter((u) => u.active).length);

  /** Photo of an employee by user ID (what the terminal camera "captures"). */
  photoOf(userId: string): string | undefined {
    return this.findByUserId(userId)?.photo;
  }

  findByUserId(userId: string): SimUser | undefined {
    const id = userId.trim();
    return this._users().find((u) => u.userId === id);
  }

  isUserIdTaken(userId: string, exceptId?: string): boolean {
    const id = userId.trim();
    return this._users().some((u) => u.userId === id && u.id !== exceptId);
  }

  create(input: SimUserInput): SimUser {
    const user: SimUser = { ...this.clean(input), id: crypto.randomUUID() };
    this.save([...this._users(), user]);
    return user;
  }

  update(id: string, input: SimUserInput): void {
    this.save(this._users().map((u) => (u.id === id ? { ...u, ...this.clean(input) } : u)));
  }

  /** Replace photos: map of user id → photo data URL. */
  setPhotos(photos: Map<string, string>): void {
    this.save(this._users().map((u) => (photos.has(u.id) ? { ...u, photo: photos.get(u.id)! } : u)));
  }

  setActive(id: string, active: boolean): void {
    this.save(this._users().map((u) => (u.id === id ? { ...u, active } : u)));
  }

  setAllActive(active: boolean): void {
    this.save(this._users().map((u) => ({ ...u, active })));
  }

  /** Add `count` random employees (inactive until activated). IDs continue after the highest existing ID. */
  generateRandom(count: number): number {
    const maxId = this._users().reduce((m, u) => Math.max(m, Number(u.userId) || 0), 1000);
    const names = new Set(this._users().map((u) => u.name));
    const fresh = randomUsers(count, maxId + 1, names).map((u) => ({ ...u, id: crypto.randomUUID() }));
    this.save([...this._users(), ...fresh]);
    return fresh.length;
  }

  remove(id: string): void {
    this.save(this._users().filter((u) => u.id !== id));
  }

  /** Five sample employees covering the interesting cases. */
  addSamples(): void {
    const year = new Date().getFullYear();
    const base = (userId: string, name: string) => ({ photo: generateAvatar(`${userId}-${name}`), active: true });
    const samples: SimUserInput[] = [
      { ...base('1001', 'Ahmed Al-Mansoori'), userId: '1001', name: 'Ahmed Al-Mansoori', cardNumber: '0012345601', password: '1234', biometrics: ['Fingerprint', 'Face'], validUntil: '' },
      { ...base('1002', 'Fatima Hassan'), userId: '1002', name: 'Fatima Hassan', cardNumber: '0012345602', password: '', biometrics: ['Face', 'Palm'], validUntil: '' },
      { ...base('1003', 'Rajesh Kumar'), userId: '1003', name: 'Rajesh Kumar', cardNumber: '0012345603', password: '5678', biometrics: ['Fingerprint'], validUntil: '' },
      { ...base('1004', 'Maria Santos'), userId: '1004', name: 'Maria Santos', cardNumber: '', password: '4321', biometrics: ['Fingerprint', 'Iris'], validUntil: '' },
      { ...base('1005', 'John Contractor'), userId: '1005', name: 'John Contractor', cardNumber: '0012345605', password: '', biometrics: ['Fingerprint'], validUntil: `${year - 1}-12-31` }
    ];
    const existing = new Set(this._users().map((u) => u.userId));
    const fresh = samples.filter((s) => !existing.has(s.userId)).map((s) => ({ ...s, id: crypto.randomUUID() }));
    this.save([...this._users(), ...fresh]);
  }

  private clean(input: SimUserInput): SimUserInput {
    return {
      ...input,
      userId: input.userId.trim(),
      name: input.name.trim(),
      cardNumber: input.cardNumber.trim(),
      password: input.password.trim()
    };
  }

  private save(users: SimUser[]): void {
    this._users.set(users);
    this.storage.write(STORAGE_KEY, users);
  }

  private load(): SimUser[] {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      const list = raw ? (JSON.parse(raw) as Partial<SimUser>[]) : [];
      // Users saved by v0.4.0 have no photo or active flag: give them an avatar and keep them active.
      return list.map((u) => ({
        ...(u as SimUser),
        photo: u.photo || generateAvatar(`${u.userId}-${u.name}`),
        active: u.active ?? true
      }));
    } catch {
      return [];
    }
  }
}
