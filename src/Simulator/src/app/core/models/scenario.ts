import { Outcome, PunchState } from './attendance';

export type ScenarioType = 'full-day' | 'morning-rush' | 'late-arrivals' | 'missed-punches' | 'night-shift' | 'duplicates' | 'failures' | 'load';

export interface ScenarioInfo {
  type: ScenarioType;
  name: string;
  icon: string;
  description: string;
}

export const SCENARIOS: ScenarioInfo[] = [
  { type: 'full-day', name: 'Full working day', icon: 'icon-sun', description: 'Each employee: Check-In ~07:30–08:15, Break-Out ~12:00, Break-In ~13:00, Check-Out ~16:00–17:30.' },
  { type: 'morning-rush', name: 'Morning rush', icon: 'icon-trending-up', description: 'Everyone checks in between 07:30 and 08:15 on the In devices; a few retries after a failed scan.' },
  { type: 'late-arrivals', name: 'Late arrivals', icon: 'icon-clock', description: 'Normal check-ins, but a share of employees arrive 10–90 minutes after the shift start.' },
  { type: 'missed-punches', name: 'Missed punches', icon: 'icon-slash', description: 'Full day, but a share of employees forget the check-out (or the check-in).' },
  { type: 'night-shift', name: 'Night shift', icon: 'icon-moon', description: 'Check-In ~21:45–22:15 on the chosen date, Check-Out ~05:45–06:30 the next morning.' },
  { type: 'duplicates', name: 'Duplicate punches', icon: 'icon-copy', description: 'Employees punch twice within a few seconds — tests the middleware de-duplication / repeat-punch flag.' },
  { type: 'failures', name: 'Verification failures', icon: 'icon-alert-octagon', description: 'Mix of No Match, Low Quality, Spoof and Not Enrolled, each followed by a successful retry.' },
  { type: 'load', name: 'Load test', icon: 'icon-activity', description: 'Random employees on random running devices at the current time, at a fixed rate, for a set duration.' }
];

export interface ScenarioConfig {
  type: ScenarioType;
  /** YYYY-MM-DD the scenario replays (not used by load test). */
  date: string;
  deviceIds: string[];
  /** How many active employees take part (0 = all active). */
  employees: number;
  /** Shift start used by "late arrivals" (HH:mm). */
  shiftStart: string;
  /** % of employees affected by the scenario's special case (late, missed, failures …). */
  percent: number;
  /** Events per second while playing; 0 = as fast as possible. */
  speed: number;
  /** Load test only. */
  loadRate: number;
  loadSeconds: number;
  /** Start stopped devices / restore network before running. */
  autoStart: boolean;
}

export interface ScenarioEvent {
  deviceId: string;
  userId: string;
  modeKey: string;
  outcome: Outcome;
  punchState: PunchState | 'Auto';
  /** Device time "YYYY-MM-DD HH:mm:ss", or undefined = now (load test). */
  at?: string;
}

export interface ScenarioRun {
  id: string;
  name: string;
  startedAt: string;
  finishedAt?: string;
  total: number;
  done: number;
  matched: number;
  failed: number;
  status: 'running' | 'paused' | 'finished' | 'stopped';
}
