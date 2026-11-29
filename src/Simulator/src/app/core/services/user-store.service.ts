import { Injectable, computed, signal } from '@angular/core';
import { SimUser, SimUserInput } from '../models/user';

const STORAGE_KEY = 'nextit.simulator.users.v1';

/** Employees enrolled on the simulated devices (shared by all devices in Phase 1). */
@Injectable({ providedIn: 'root' })
export class UserStore {
  private readonly _users = signal<SimUser[]>(this.load());
  readonly users = this._users.asReadonly();
  readonly count = computed(() => this._users().length);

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

  remove(id: string): void {
    this.save(this._users().filter((u) => u.id !== id));
  }

  /** Five sample employees covering the interesting cases. */
  addSamples(): void {
    const year = new Date().getFullYear();
    const samples: SimUserInput[] = [
      { userId: '1001', name: 'Ahmed Al-Mansoori', cardNumber: '0012345601', password: '1234', biometrics: ['Fingerprint', 'Face'], validUntil: '' },
      { userId: '1002', name: 'Fatima Hassan', cardNumber: '0012345602', password: '', biometrics: ['Face', 'Palm'], validUntil: '' },
      { userId: '1003', name: 'Rajesh Kumar', cardNumber: '0012345603', password: '5678', biometrics: ['Fingerprint'], validUntil: '' },
      { userId: '1004', name: 'Maria Santos', cardNumber: '', password: '4321', biometrics: ['Fingerprint', 'Iris'], validUntil: '' },
      { userId: '1005', name: 'John Contractor', cardNumber: '0012345605', password: '', biometrics: ['Fingerprint'], validUntil: `${year - 1}-12-31` }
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
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(users));
    } catch {
      // memory only
    }
  }

  private load(): SimUser[] {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      return raw ? (JSON.parse(raw) as SimUser[]) : [];
    } catch {
      return [];
    }
  }
}
