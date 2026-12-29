import { Injectable, inject, signal } from '@angular/core';
import { TrafficEntry } from '../models/protocol';
import { ProtocolSettingsStore } from './protocol-settings.service';
import { t } from 'src/app/core/i18n/i18n';

export interface AdmsRequest {
  serialNumber: string;
  deviceName: string;
  method: 'GET' | 'POST';
  /** Path + query starting with /iclock/ */
  url: string;
  kind: TrafficEntry['kind'];
  /** Text body, or text header + binary for ATTPHOTO. */
  body?: string | Blob;
  /** Readable version of the body for the traffic log. */
  bodyPreview?: string;
}

export interface AdmsResponse {
  ok: boolean;
  status: number;
  body: string;
}

const MAX_TRAFFIC = 200;
const TIMEOUT_MS = 8000;

/**
 * Sends device requests either to a real ADMS server (fetch) or to a built-in mock,
 * and records every exchange in the traffic log.
 */
@Injectable({ providedIn: 'root' })
export class AdmsTransport {
  private readonly settings = inject(ProtocolSettingsStore);

  private readonly _traffic = signal<TrafficEntry[]>([]);
  /** Newest first, in memory only. */
  readonly traffic = this._traffic.asReadonly();

  async send(req: AdmsRequest): Promise<AdmsResponse> {
    const started = performance.now();
    const s = this.settings.settings();
    let res: AdmsResponse;
    try {
      res = s.mode === 'mock' ? await this.mock(req, s.mockFailRate) : await this.http(s.serverUrl, req);
    } catch (e) {
      res = { ok: false, status: 0, body: e instanceof Error ? e.message : String(e) };
    }
    this.record(req, res, Math.round(performance.now() - started));
    return res;
  }

  clear(): void {
    this._traffic.set([]);
  }

  // ---------- real server ----------

  private async http(base: string, req: AdmsRequest): Promise<AdmsResponse> {
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), TIMEOUT_MS);
    try {
      const r = await fetch(base + req.url, {
        method: req.method,
        body: req.method === 'POST' ? req.body : undefined,
        // text/plain keeps text requests "simple" (no CORS preflight), like a real terminal.
        headers: typeof req.body === 'string' ? { 'Content-Type': 'text/plain' } : undefined,
        signal: ctrl.signal
      });
      const body = await r.text();
      return { ok: r.ok, status: r.status, body };
    } catch {
      throw new Error(ctrl.signal.aborted ? t('Timeout') : t('Network error (server not running, wrong URL, or CORS blocked)'));
    } finally {
      clearTimeout(timer);
    }
  }

  // ---------- built-in mock server ----------

  private async mock(req: AdmsRequest, failRate: number): Promise<AdmsResponse> {
    await new Promise((r) => setTimeout(r, 80 + Math.random() * 170));
    if (Math.random() * 100 < failRate) {
      return { ok: false, status: 503, body: 'Service Unavailable (mock failure)' };
    }
    const q = new URLSearchParams(req.url.split('?')[1] ?? '');
    const path = req.url.split('?')[0];

    if (path === '/iclock/cdata' && req.method === 'GET') {
      return {
        ok: true,
        status: 200,
        body: [
          `GET OPTION FROM: ${q.get('SN')}`,
          'Stamp=0',
          'OpStamp=0',
          'PhotoStamp=0',
          'ErrorDelay=10',
          'Delay=10',
          'TransTimes=00:00;14:05',
          'TransInterval=1',
          'TransFlag=1111111111',
          'Realtime=1',
          'Encrypt=0',
          'TimeZone=3'
        ].join('\n')
      };
    }
    if (path === '/iclock/cdata' && req.method === 'POST') {
      const lines = typeof req.body === 'string' ? req.body.split('\n').filter((l) => l.trim()).length : 0;
      return { ok: true, status: 200, body: `OK: ${lines}` };
    }
    return { ok: true, status: 200, body: 'OK' };
  }

  private record(req: AdmsRequest, res: AdmsResponse, ms: number): void {
    const entry: TrafficEntry = {
      id: crypto.randomUUID(),
      at: new Date().toISOString(),
      serialNumber: req.serialNumber,
      deviceName: req.deviceName,
      method: req.method,
      url: req.url,
      kind: req.kind,
      requestBody: req.bodyPreview ?? (typeof req.body === 'string' ? req.body : ''),
      status: res.status,
      responseBody: res.body,
      ok: res.ok,
      ms
    };
    this._traffic.set([entry, ...this._traffic()].slice(0, MAX_TRAFFIC));
  }
}
