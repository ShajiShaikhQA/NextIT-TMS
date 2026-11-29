import { VirtualDevice } from './device';

/** Current time on the device's own clock: real time + drift, shown in the device's time zone. */
export function deviceClock(device: Pick<VirtualDevice, 'timeZone' | 'clockOffsetSeconds'>, now: number = Date.now()): string {
  const t = new Date(now + device.clockOffsetSeconds * 1000);
  try {
    return new Intl.DateTimeFormat('en-GB', {
      timeZone: device.timeZone,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hour12: false
    }).format(t);
  } catch {
    return t.toISOString();
  }
}
