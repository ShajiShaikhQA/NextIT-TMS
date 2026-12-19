/** Kind of terminal being simulated. */
export type DeviceType = 'Attendance' | 'Access';

/** Which way people pass through the device. */
export type DeviceDirection = 'In' | 'Out' | 'InOut';

/** How the device talks to the middleware. */
export type DeviceProtocol = 'Push' | 'Pull';

/** Power state of the device. */
export type DeviceStatus = 'Stopped' | 'Running' | 'Rebooting';

/** Network link between the device and the middleware. */
export type NetworkState = 'Connected' | 'Lost';

/** What the operator sees: power + network combined. */
export type DeviceState = 'Online' | 'Offline' | 'Stopped' | 'Rebooting';

export interface VirtualDevice {
  id: string;
  serialNumber: string;
  name: string;
  location: string;
  type: DeviceType;
  direction: DeviceDirection;
  model: string;
  firmware: string;
  protocol: DeviceProtocol;
  ipAddress: string;
  /** IANA time zone the device clock runs in, e.g. Asia/Qatar. */
  timeZone: string;
  /** Simulated clock drift in seconds (+ ahead, - behind). */
  clockOffsetSeconds: number;
  /** Max attendance logs the device can hold before "buffer full". */
  bufferCapacity: number;
  /** Attendance logs stored on the device (sent or not), until the logs are cleared. */
  bufferUsed: number;
  status: DeviceStatus;
  network: NetworkState;
  /** When a reboot finishes (ISO time); set while status is Rebooting. */
  rebootUntil?: string;
  /** Last heartbeat sent while online (ISO time). */
  lastHeartbeatAt?: string;
  createdAt: string;
  updatedAt: string;
  /** Users stored in the device's memory (enrolled here or sent by NextIT Bridge). */
  users?: DeviceUser[];
}

/** A user in a device's memory, with the templates the device holds. */
export interface DeviceUser {
  /** User ID on the device (ZKTeco PIN). */
  pin: string;
  name: string;
  privilege: 'User' | 'Admin';
  card?: string;
  password?: string;
  /** Templates by key: "F0" … "F9" (fingers), "FACE", "PALM". Values are sample Base64 data. */
  templates: Record<string, string>;
  /** "device": enrolled on this device; "server": written by NextIT Bridge. */
  source: 'device' | 'server';
  /** False until a user enrolled here was uploaded to the server (OPERLOG). */
  uploaded: boolean;
  enrolledAt: string;
}

/** Sample template data standing in for a real fingerprint / face / palm template. */
export function sampleTemplate(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(48));
  return btoa(String.fromCharCode(...bytes));
}

export function userFingers(u: DeviceUser): number[] {
  return Object.keys(u.templates).filter((k) => /^F\d$/.test(k)).map((k) => +k.slice(1)).sort();
}

/** ZKTeco OPERLOG lines for a user and the user's templates. */
export function operLogLines(u: DeviceUser): string[] {
  const lines = [
    `USER PIN=${u.pin}\tName=${u.name}\tPri=${u.privilege === 'Admin' ? 14 : 0}\tPasswd=${u.password ?? ''}\tCard=${u.card ?? ''}\tGrp=1\tTZ=0000000000000000\tVerify=0`
  ];
  for (const f of userFingers(u)) {
    const t = u.templates[`F${f}`];
    lines.push(`FP PIN=${u.pin}\tFID=${f}\tSize=${t.length}\tValid=1\tTMP=${t}`);
  }
  if (u.templates['FACE']) lines.push(`FACE PIN=${u.pin}\tFID=0\tSIZE=${u.templates['FACE'].length}\tVALID=1\tTMP=${u.templates['FACE']}`);
  if (u.templates['PALM'])
    lines.push(`BIODATA Pin=${u.pin}\tNo=0\tIndex=0\tValid=1\tDuress=0\tType=8\tMajorVer=0\tMinorVer=0\tFormat=0\tTmp=${u.templates['PALM']}`);
  return lines;
}

/** Fields the user edits in the form. */
export type DeviceInput = Omit<
  VirtualDevice,
  'id' | 'bufferUsed' | 'status' | 'network' | 'rebootUntil' | 'lastHeartbeatAt' | 'createdAt' | 'updatedAt' | 'users'
>;

export const DEVICE_MODELS: Record<DeviceType, string[]> = {
  Attendance: ['SpeedFace-V5L', 'SpeedFace-V4L', 'MB460', 'K40 Pro', 'uFace 800'],
  Access: ['inBio 160', 'inBio 260', 'inBio 460', 'C3-200', 'C3-400']
};

export const TIME_ZONES = ['Asia/Qatar', 'Asia/Riyadh', 'Asia/Dubai', 'Asia/Kuwait', 'Asia/Bahrain', 'Asia/Kolkata', 'Europe/London', 'UTC'];

export const DIRECTION_LABELS: Record<DeviceDirection, string> = {
  In: 'In',
  Out: 'Out',
  InOut: 'In / Out'
};

/** Seconds between heartbeats while a device is online (ZKTeco ADMS default is about 10–30 s). */
export const HEARTBEAT_SECONDS = 10;

/** How long a simulated reboot takes. */
export const REBOOT_SECONDS = 8;

export function deviceState(d: Pick<VirtualDevice, 'status' | 'network'>): DeviceState {
  if (d.status === 'Stopped') return 'Stopped';
  if (d.status === 'Rebooting') return 'Rebooting';
  return d.network === 'Connected' ? 'Online' : 'Offline';
}

export function isBufferFull(d: Pick<VirtualDevice, 'bufferUsed' | 'bufferCapacity'>): boolean {
  return d.bufferUsed >= d.bufferCapacity;
}

export const STATE_BADGE: Record<DeviceState, string> = {
  Online: 'bg-success',
  Offline: 'bg-danger',
  Stopped: 'bg-secondary',
  Rebooting: 'bg-warning'
};
