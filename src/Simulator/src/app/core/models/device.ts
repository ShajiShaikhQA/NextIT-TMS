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
}

/** Fields the user edits in the form. */
export type DeviceInput = Omit<
  VirtualDevice,
  'id' | 'bufferUsed' | 'status' | 'network' | 'rebootUntil' | 'lastHeartbeatAt' | 'createdAt' | 'updatedAt'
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
