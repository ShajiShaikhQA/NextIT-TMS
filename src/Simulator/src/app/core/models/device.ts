/** Kind of terminal being simulated. */
export type DeviceType = 'Attendance' | 'Access';

/** Which way people pass through the device. */
export type DeviceDirection = 'In' | 'Out' | 'InOut';

/** How the device talks to the middleware. */
export type DeviceProtocol = 'Push' | 'Pull';

/** Runtime state. Start/stop/reboot arrive with Fleet Control (v0.3.0). */
export type DeviceStatus = 'Stopped' | 'Running' | 'Offline';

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
  /** Logs currently in the device buffer, not yet sent to the middleware. */
  bufferUsed: number;
  status: DeviceStatus;
  createdAt: string;
  updatedAt: string;
}

/** Fields the user edits in the form. */
export type DeviceInput = Omit<VirtualDevice, 'id' | 'bufferUsed' | 'status' | 'createdAt' | 'updatedAt'>;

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
