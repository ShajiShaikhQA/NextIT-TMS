import { Injectable, inject, signal } from '@angular/core';

import { VerifyAttempt } from '../models/attendance';
import { VirtualDevice, deviceState } from '../models/device';
import { PushSession, newSession } from '../models/protocol';
import { ActivityLog } from './activity-log.service';
import { AdmsTransport } from './adms-transport.service';
import { AttendanceService } from './attendance.service';
import { DeviceStore } from './device-store.service';
import { ProtocolSettingsStore } from './protocol-settings.service';
import { UserStore } from './user-store.service';

/**
 * ZKTeco ADMS "Push" client for every online Push device:
 *   1. Handshake  GET  /iclock/cdata?SN=…&options=all   → server options (Delay, ErrorDelay, TransInterval …)
 *   2. Upload     POST /iclock/cdata?SN=…&table=ATTLOG  → "OK" / "OK: n"; records stay buffered until OK
 *   3. Photo      POST /iclock/fdata?SN=…&table=ATTPHOTO
 *   4. Heartbeat  GET  /iclock/getrequest?SN=…          → "OK" or commands ("C:<id>:<cmd>")
 *   5. Reply      POST /iclock/devicecmd?SN=…           → "ID=<id>&Return=0&CMD=<cmd>"
 */
@Injectable({ providedIn: 'root' })
export class PushService {
  private readonly devices = inject(DeviceStore);
  private readonly attendance = inject(AttendanceService);
  private readonly transport = inject(AdmsTransport);
  private readonly settings = inject(ProtocolSettingsStore);
  private readonly activity = inject(ActivityLog);
  private readonly users = inject(UserStore);

  private readonly _sessions = signal<Record<string, PushSession>>({});
  /** Push session per device id. */
  readonly sessions = this._sessions.asReadonly();

  private timer?: ReturnType<typeof setInterval>;

  start(): void {
    if (this.timer) return;
    this.timer = setInterval(() => this.tick(), 1000);
  }

  /** Force an upload attempt now. */
  sendNow(d: VirtualDevice): void {
    this.patch(d.id, { nextUploadAt: 0, nextActionAt: 0 });
  }

  /** Drop the session so the device handshakes again. */
  reconnect(d: VirtualDevice): void {
    this.patch(d.id, newSession());
  }

  /** Test the configured server with a handshake from a fake serial. */
  async testConnection(): Promise<string> {
    const r = await this.transport.send({
      serialNumber: 'TEST0000001',
      deviceName: 'Connection test',
      method: 'GET',
      url: '/iclock/cdata?SN=TEST0000001&options=all&pushver=2.4.1&language=69',
      kind: 'Test'
    });
    return r.ok ? `Connected — server replied: ${r.body.split('\n')[0]}` : `Failed (${r.status || 'no response'}): ${r.body}`;
  }

  // ---------- engine ----------

  private tick(): void {
    const s = this.settings.settings();
    const now = Date.now();

    for (const d of this.devices.devices()) {
      if (d.protocol !== 'Push') continue;
      const session = this._sessions()[d.id] ?? newSession();
      const online = s.enabled && deviceState(d) === 'Online';

      if (!online) {
        // Power off, reboot or network loss ends the session; the device handshakes again later.
        if (session.handshakeDone) this.patch(d.id, { ...newSession(), sentThisSession: session.sentThisSession });
        continue;
      }
      if (!this._sessions()[d.id]) this.patch(d.id, session);
      if (session.busy || now < session.nextActionAt) continue;

      if (!session.handshakeDone) {
        void this.handshake(d);
      } else if (this.attendance.pendingLogs(d.id).length > 0 && now >= session.nextUploadAt) {
        void this.upload(d);
      } else if (!session.lastHeartbeatOk || now - Date.parse(session.lastHeartbeatOk) >= session.delaySeconds * 1000) {
        void this.heartbeat(d);
      }
    }
  }

  private async handshake(d: VirtualDevice): Promise<void> {
    this.patch(d.id, { busy: true });
    const r = await this.transport.send({
      serialNumber: d.serialNumber,
      deviceName: d.name,
      method: 'GET',
      url: `/iclock/cdata?SN=${encodeURIComponent(d.serialNumber)}&options=all&pushver=2.4.1&language=69`,
      kind: 'Handshake'
    });
    if (r.ok) {
      const opt = this.parseOptions(r.body);
      this.patch(d.id, {
        busy: false,
        handshakeDone: true,
        delaySeconds: Number(opt['Delay']) || 10,
        errorDelaySeconds: Number(opt['ErrorDelay']) || 10,
        transIntervalMinutes: Number(opt['TransInterval']) || 1,
        stamp: opt['Stamp'] ?? opt['ATTLOGStamp'] ?? '0',
        lastError: undefined,
        nextActionAt: 0
      });
      this.activity.add('Connected to NextIT Bridge (ADMS handshake)', 'success', d);
    } else {
      this.fail(d, `Handshake failed: ${r.status || ''} ${r.body}`.trim());
    }
  }

  private async heartbeat(d: VirtualDevice): Promise<void> {
    this.patch(d.id, { busy: true });
    const r = await this.transport.send({
      serialNumber: d.serialNumber,
      deviceName: d.name,
      method: 'GET',
      url: `/iclock/getrequest?SN=${encodeURIComponent(d.serialNumber)}`,
      kind: 'Heartbeat'
    });
    if (!r.ok) {
      this.fail(d, `Heartbeat failed: ${r.status || ''} ${r.body}`.trim());
      return;
    }
    const nowIso = new Date().toISOString();
    this.devices.patch(d.id, { lastHeartbeatAt: nowIso });
    this.patch(d.id, { busy: false, lastHeartbeatOk: nowIso, lastError: undefined });

    // Commands from the server look like "C:123:DATA UPDATE USERINFO ...". Acknowledge them.
    const commands = r.body
      .split('\n')
      .map((l) => l.trim())
      .filter((l) => l.startsWith('C:'));
    for (const c of commands) {
      const [, id, ...rest] = c.split(':');
      const cmd = rest.join(':').trim().split(' ')[0] || 'UNKNOWN';
      this.activity.add(`Command received: ${rest.join(':').trim()}`, 'info', d);
      await this.transport.send({
        serialNumber: d.serialNumber,
        deviceName: d.name,
        method: 'POST',
        url: `/iclock/devicecmd?SN=${encodeURIComponent(d.serialNumber)}`,
        kind: 'Command reply',
        body: `ID=${id}&Return=0&CMD=${cmd}`
      });
    }
  }

  private async upload(d: VirtualDevice): Promise<void> {
    const s = this.settings.settings();
    const batch = this.attendance.pendingLogs(d.id).slice(0, s.batchSize);
    if (batch.length === 0) return;
    this.patch(d.id, { busy: true });

    // ATTLOG line: PIN \t Time \t Status \t Verify \t WorkCode \t Reserved \t Reserved
    const body = batch.map((a) => [a.log!.userId, a.log!.deviceTime, a.log!.punchCode, a.log!.verifyCode, 0, 0, 0].join('\t')).join('\n');
    const session = this._sessions()[d.id];
    const r = await this.transport.send({
      serialNumber: d.serialNumber,
      deviceName: d.name,
      method: 'POST',
      url: `/iclock/cdata?SN=${encodeURIComponent(d.serialNumber)}&table=ATTLOG&Stamp=${session?.stamp ?? '0'}`,
      kind: 'ATTLOG',
      body
    });

    if (r.ok && /^OK/i.test(r.body.trim())) {
      this.attendance.markSent(
        d.id,
        batch.map((a) => a.log!.logId)
      );
      const nowIso = new Date().toISOString();
      this.patch(d.id, {
        busy: false,
        lastUploadAt: nowIso,
        sentThisSession: (this._sessions()[d.id]?.sentThisSession ?? 0) + batch.length,
        nextUploadAt: s.realtime ? 0 : Date.now() + (session?.transIntervalMinutes ?? 1) * 60000,
        lastError: undefined
      });
      this.activity.add(`Uploaded ${batch.length} attendance log(s) to NextIT Bridge`, 'success', d);
      if (s.uploadPhotos) await this.uploadPhotos(d, batch);
    } else {
      // No OK → keep the records; the device resends after ErrorDelay.
      this.fail(d, `ATTLOG upload failed: ${r.status || ''} ${r.body}`.trim(), true);
    }
  }

  private async uploadPhotos(d: VirtualDevice, batch: VerifyAttempt[]): Promise<void> {
    for (const a of batch) {
      const photo = a.photo ?? this.users.photoOf(a.userId);
      if (!photo || !a.log) continue;
      try {
        const jpeg = await this.jpegBytes(photo);
        const name = `${a.log.deviceTime.replace(/[-: ]/g, '')}-${a.log.userId}.jpg`;
        const header = `PIN=${name}\nSN=${d.serialNumber}\nsize=${jpeg.byteLength}\nCMD=uploadphoto\0`;
        await this.transport.send({
          serialNumber: d.serialNumber,
          deviceName: d.name,
          method: 'POST',
          url: `/iclock/fdata?SN=${encodeURIComponent(d.serialNumber)}&table=ATTPHOTO&Stamp=0`,
          kind: 'ATTPHOTO',
          body: new Blob([header, jpeg], { type: 'application/octet-stream' }),
          bodyPreview: `${header.replace('\0', '\\0')}<${jpeg.byteLength} bytes JPEG>`
        });
      } catch {
        // A photo that fails is skipped; the attendance record is already delivered.
      }
    }
  }

  private async jpegBytes(dataUrl: string): Promise<ArrayBuffer> {
    const { toJpeg } = await import('../models/avatar');
    const jpeg = dataUrl.startsWith('data:image/jpeg') ? dataUrl : await toJpeg(dataUrl);
    return (await fetch(jpeg)).arrayBuffer();
  }

  private fail(d: VirtualDevice, message: string, upload = false): void {
    const s = this._sessions()[d.id] ?? newSession();
    const retryAt = Date.now() + s.errorDelaySeconds * 1000;
    this.patch(d.id, { busy: false, lastError: message, nextActionAt: retryAt, ...(upload ? { nextUploadAt: retryAt } : {}) });
    this.activity.add(`${message} — retry in ${s.errorDelaySeconds}s`, 'danger', d);
  }

  private parseOptions(body: string): Record<string, string> {
    const out: Record<string, string> = {};
    for (const line of body.split(/\r?\n/)) {
      const i = line.indexOf('=');
      if (i > 0) out[line.slice(0, i).trim()] = line.slice(i + 1).trim();
    }
    return out;
  }

  private patch(id: string, changes: Partial<PushSession>): void {
    const current = this._sessions()[id] ?? newSession();
    this._sessions.set({ ...this._sessions(), [id]: { ...current, ...changes } });
  }
}
