/** Weekdays as in JS Date.getDay(): 0 = Sunday … 6 = Saturday. */
export const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];

/** ZKTeco-style "time zone": allowed time window per weekday. Empty from/to = no access that day. */
export interface AccessTimeZone {
  id: string;
  name: string;
  /** Index 0..6 (Sun..Sat) → [from, to] as HH:mm. */
  days: { from: string; to: string }[];
  /** Holidays deny access in this zone (24/7 zones usually ignore holidays). */
  holidaysApply: boolean;
  /** "bridge" when NextIT Bridge sent it (read-only here). */
  source?: 'bridge';
}

export interface Holiday {
  id: string;
  date: string; // YYYY-MM-DD
  name: string;
  source?: 'bridge';
}

export interface AccessGroup {
  id: string;
  name: string;
  timeZoneId: string;
  /** Every door, present and future. */
  allDoors: boolean;
  doorIds: string[];
  /** Everyone, present and future. */
  allUsers: boolean;
  /** Employee user IDs when allUsers is false. */
  userIds: string[];
  /** "bridge" when built from NextIT Bridge's user authorizations for one device (read-only here). */
  source?: 'bridge';
  /** The device whose authorizations made this group (Bridge groups only). */
  deviceId?: string;
}

export type DoorMode = 'Normal' | 'Locked down' | 'Emergency open';

/** A door controlled by an access-control device (inBio / C3 panels have 1, 2 or 4 doors). */
export interface Door {
  id: string;
  deviceId: string;
  number: number;
  name: string;
  /** True when someone renamed the door; otherwise its name follows the device name. */
  customName?: boolean;
  mode: DoorMode;
  /** Seconds the lock stays released after a granted access. */
  unlockSeconds: number;
  /** Seconds the door may stay open before a "held open" alarm. */
  heldOpenSeconds: number;
  /** ISO time until which the lock is released (granted / exit button / remote open). */
  unlockedUntil?: string;
  /** Door sensor. */
  sensor: 'Closed' | 'Open';
  openedAt?: string;
}

export type AlarmKind = 'Door forced open' | 'Door held open' | 'Duress' | 'Anti-passback' | 'Emergency open' | 'Lock down';

export interface AccessEvent {
  id: string;
  at: string;
  deviceTime: string;
  doorId?: string;
  doorName: string;
  deviceName: string;
  userId?: string;
  userName?: string;
  event: string;
  granted?: boolean;
  alarm?: AlarmKind;
  acknowledged?: boolean;
  /** Device id, door number, ZKTeco event code and direction: what is reported to NextIT Bridge (rtlog). */
  deviceId?: string;
  doorNumber?: number;
  code?: number;
  direction?: 'In' | 'Out';
  /** False until the event was sent to NextIT Bridge. Events from older versions have no flag and are not sent. */
  sent?: boolean;
}

export interface AccessState {
  timeZones: AccessTimeZone[];
  holidays: Holiday[];
  groups: AccessGroup[];
  doors: Door[];
  /** Device ids with anti-passback on. */
  antiPassback: string[];
  /** Devices whose access rules come from NextIT Bridge (their doors ignore the groups made here). */
  bridgeManaged?: string[];
  /** Last direction per "deviceId:userId", for anti-passback. */
  lastDirection: Record<string, 'In' | 'Out'>;
  events: AccessEvent[];
}

/** Doors per access panel model: inBio 160 / 260 / 460 → 1 / 2 / 4, C3-200 / C3-400 → 2 / 4. */
export function doorCount(model: string): number {
  const m = /(?:inBio\s*|C3-)(\d)/i.exec(model);
  return m ? Math.max(1, Math.min(4, Number(m[1]))) : 1;
}

const allDay = { from: '00:00', to: '23:59' };
const none = { from: '', to: '' };
const office = { from: '07:00', to: '19:00' };

export const DEFAULT_TIME_ZONES: AccessTimeZone[] = [
  { id: 'tz-247', name: '24/7', days: Array(7).fill(allDay), holidaysApply: false },
  // Qatar work week: Sunday–Thursday.
  { id: 'tz-office', name: 'Office hours (Sun–Thu 07:00–19:00)', days: [office, office, office, office, office, none, none], holidaysApply: true }
];

export const DEFAULT_GROUPS: AccessGroup[] = [
  { id: 'grp-all', name: 'All users — office hours', timeZoneId: 'tz-office', allDoors: true, doorIds: [], allUsers: true, userIds: [] }
];
