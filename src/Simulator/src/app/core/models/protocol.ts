/** How the simulator reaches the middleware. */
export type TransportMode = 'mock' | 'http';

export interface ProtocolSettings {
  /** Master switch for Push devices. */
  enabled: boolean;
  /** "mock": built-in fake server inside the browser. "http": real ADMS server at `serverUrl`. */
  mode: TransportMode;
  /** Base URL of the ADMS server, e.g. http://localhost:7081 (the device adds /iclock/...). */
  serverUrl: string;
  /** Upload each punch at once (Realtime=1) instead of waiting for the next transfer interval. */
  realtime: boolean;
  /** Max attendance records per ATTLOG upload. */
  batchSize: number;
  /** Upload the captured photo (ATTPHOTO) after each attendance record. */
  uploadPhotos: boolean;
  /** Built-in mock only: % of requests that fail, to test resends. */
  mockFailRate: number;
  /** Settings format; 2 = devices talk to NextIT Bridge by default (older saved settings are moved over once). */
  revision?: number;
}

export const DEFAULT_PROTOCOL_SETTINGS: ProtocolSettings = {
  enabled: true,
  mode: 'http',
  serverUrl: 'http://localhost:7081',
  realtime: true,
  batchSize: 50,
  uploadPhotos: true,
  mockFailRate: 0,
  revision: 2
};

/** One HTTP exchange between a device and the server. */
export interface TrafficEntry {
  id: string;
  at: string;
  serialNumber: string;
  deviceName: string;
  method: 'GET' | 'POST';
  /** Path + query, e.g. /iclock/cdata?SN=…&table=ATTLOG */
  url: string;
  kind: 'Handshake' | 'Heartbeat' | 'ATTLOG' | 'OPERLOG' | 'RTLOG' | 'ATTPHOTO' | 'Command reply' | 'Test';
  requestBody: string;
  status: number;
  responseBody: string;
  ok: boolean;
  ms: number;
}

/** Live push-session state of one device (kept in memory; a page reload starts new sessions). */
export interface PushSession {
  handshakeDone: boolean;
  /** Heartbeat interval from the server's "Delay=" option. */
  delaySeconds: number;
  /** Retry wait after an error, from "ErrorDelay=". */
  errorDelaySeconds: number;
  /** Transfer interval in minutes from "TransInterval=" (used when Realtime is off). */
  transIntervalMinutes: number;
  /** Last ATTLOG stamp the server reported. */
  stamp: string;
  busy: boolean;
  nextActionAt: number;
  nextUploadAt: number;
  lastHeartbeatOk?: string;
  lastUploadAt?: string;
  sentThisSession: number;
  lastError?: string;
}

export function newSession(): PushSession {
  return {
    handshakeDone: false,
    delaySeconds: 10,
    errorDelaySeconds: 10,
    transIntervalMinutes: 1,
    stamp: '0',
    busy: false,
    nextActionAt: 0,
    nextUploadAt: 0,
    sentThisSession: 0
  };
}
