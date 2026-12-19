/** Single verification factors a terminal supports. */
export type Factor = 'Fingerprint' | 'Face' | 'Card' | 'Password' | 'Palm' | 'Iris';

export const FACTORS: Factor[] = ['Fingerprint', 'Face', 'Card', 'Password', 'Palm', 'Iris'];

export const FACTOR_ICONS: Record<Factor, string> = {
  Fingerprint: 'icon-target',
  Face: 'icon-aperture',
  Card: 'icon-credit-card',
  Password: 'icon-hash',
  Palm: 'icon-pause-circle',
  Iris: 'icon-eye'
};

/** An employee enrolled on the simulated devices. */
export interface SimUser {
  id: string;
  /** Enroll number / badge number used by the device (ZKTeco "PIN"). */
  userId: string;
  name: string;
  cardNumber: string;
  password: string;
  /** Biometric templates enrolled on the device. Card / Password count as enrolled when their value is set. */
  biometrics: Factor[];
  /** Last valid day (YYYY-MM-DD); empty = no expiry. */
  validUntil: string;
  /** Employee photo as a data URL (generated avatar, upload or webcam capture). */
  photo: string;
  /** Name of the file in Bridge's photo folder that the photo came from (so each new user gets a different one). */
  photoFile?: string;
  /** Only active users can punch. */
  active: boolean;
}

export type SimUserInput = Omit<SimUser, 'id'>;

/** Factors the user can actually use. */
export function enrolledFactors(u: SimUser): Factor[] {
  const f: Factor[] = [...u.biometrics.filter((b) => b !== 'Card' && b !== 'Password')];
  if (u.cardNumber) f.push('Card');
  if (u.password) f.push('Password');
  return f;
}
