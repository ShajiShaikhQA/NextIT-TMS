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

/** "YYYY-MM-DD HH:mm:ss" on the device clock: real time + drift, in the device's time zone. */
export function deviceTimestamp(d: Pick<VirtualDevice, 'timeZone' | 'clockOffsetSeconds'>, now: number = Date.now()): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: d.timeZone,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23'
  }).formatToParts(new Date(now + d.clockOffsetSeconds * 1000));
  const p = (t: string) => parts.find((x) => x.type === t)?.value ?? '00';
  return `${p('year')}-${p('month')}-${p('day')} ${p('hour')}:${p('minute')}:${p('second')}`;
}
