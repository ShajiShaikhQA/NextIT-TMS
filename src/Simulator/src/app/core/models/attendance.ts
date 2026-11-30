import { Factor } from './user';

/**
 * A verification mode is one factor, or two factors that must both pass (e.g. Card + Fingerprint).
 * `code` is the VERIFY value written into ATTLOG. Confirmed against open-source ADMS servers:
 * 0 Password, 1 Fingerprint, 2 Card, 15 Face, 25 Palm (3 Password+Fingerprint, 4 Fingerprint+Card are
 * used by some firmware). Iris and the other combinations vary by firmware; we send the values below,
 * and the middleware keeps its own mapping table.
 */
export interface VerifyMode {
  key: string;
  label: string;
  factors: Factor[];
  code: number;
}

export const VERIFY_MODES: VerifyMode[] = [
  { key: 'fp', label: 'Fingerprint', factors: ['Fingerprint'], code: 1 },
  { key: 'face', label: 'Face', factors: ['Face'], code: 15 },
  { key: 'card', label: 'Card', factors: ['Card'], code: 2 },
  { key: 'pw', label: 'Password / PIN', factors: ['Password'], code: 0 },
  { key: 'palm', label: 'Palm', factors: ['Palm'], code: 25 },
  { key: 'iris', label: 'Iris', factors: ['Iris'], code: 26 },
  { key: 'card-fp', label: 'Card + Fingerprint', factors: ['Card', 'Fingerprint'], code: 4 },
  { key: 'fp-pw', label: 'Fingerprint + Password', factors: ['Fingerprint', 'Password'], code: 3 },
  { key: 'card-pw', label: 'Card + Password', factors: ['Card', 'Password'], code: 11 },
  { key: 'face-card', label: 'Face + Card', factors: ['Face', 'Card'], code: 18 },
  { key: 'face-fp', label: 'Face + Fingerprint', factors: ['Face', 'Fingerprint'], code: 16 }
];

/** What happens when the user presents the factor. "Auto" decides from the user's enrollment and expiry. */
export type Outcome = 'Auto' | 'Match' | 'No Match' | 'Low Quality' | 'Spoof' | 'Not Enrolled' | 'Expired';

export const OUTCOMES: Outcome[] = ['Auto', 'Match', 'No Match', 'Low Quality', 'Spoof', 'Not Enrolled', 'Expired'];

/** ZKTeco punch states (the "status" field in ATTLOG). */
export type PunchState = 'Check-In' | 'Check-Out' | 'Break-Out' | 'Break-In' | 'OT-In' | 'OT-Out';

export const PUNCH_STATES: PunchState[] = ['Check-In', 'Check-Out', 'Break-Out', 'Break-In', 'OT-In', 'OT-Out'];

export const PUNCH_CODES: Record<PunchState, number> = {
  'Check-In': 0,
  'Check-Out': 1,
  'Break-Out': 2,
  'Break-In': 3,
  'OT-In': 4,
  'OT-Out': 5
};

/**
 * Automatic state switch by device time, like ZKTeco "Auto State" schedules.
 * Each rule applies from `from` (HH:mm) until the next rule.
 */
export const AUTO_STATE_RULES: { from: string; state: PunchState }[] = [
  { from: '00:00', state: 'Check-In' },
  { from: '11:30', state: 'Break-Out' },
  { from: '12:30', state: 'Break-In' },
  { from: '15:00', state: 'Check-Out' },
  { from: '19:00', state: 'OT-In' },
  { from: '22:00', state: 'OT-Out' }
];

export function autoState(hhmm: string): PunchState {
  let state = AUTO_STATE_RULES[0].state;
  for (const r of AUTO_STATE_RULES) if (hhmm >= r.from) state = r.state;
  return state;
}

/** Result shown on the device screen and kept in the attempts list. */
export type AttemptResult =
  | Exclude<Outcome, 'Auto'>
  | 'Unknown User'
  | 'Inactive'
  | 'Device Off'
  | 'Buffer Full'
  // access control (Access devices)
  | 'No Access'
  | 'Outside Time Zone'
  | 'Holiday'
  | 'Anti-passback'
  | 'Door Locked';

/** Every verification attempt, successful or not. Successful ones carry an attendance log. */
export interface VerifyAttempt {
  id: string;
  deviceId: string;
  deviceName: string;
  serialNumber: string;
  userId: string;
  userName: string;
  mode: string;
  result: AttemptResult;
  /** Device-local time of the attempt, "YYYY-MM-DD HH:mm:ss" (includes clock drift). */
  deviceTime: string;
  /** Real time (ISO, UTC). */
  realTime: string;
  /** Present when the attempt produced an attendance log. */
  log?: AttendanceLog;
  /** Photo captured at the terminal (data URL); kept for the most recent attempts only. */
  photo?: string;
  /** Access devices: door name and reader side. */
  door?: string;
  reader?: 'In' | 'Out';
  duress?: boolean;
}

/** Attendance log as stored in the device buffer (ZKTeco ATTLOG fields). */
export interface AttendanceLog {
  /** Sequential log number on the device. */
  logId: number;
  userId: string;
  deviceTime: string;
  punchState: PunchState;
  punchCode: number;
  verifyCode: number;
  /** Queued in the device buffer until the middleware takes it (v0.5.0 Push / v0.8.0 Pull). */
  sent: boolean;
}
