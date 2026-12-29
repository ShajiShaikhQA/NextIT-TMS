import { Injectable, inject, signal } from '@angular/core';

import { VerifyAttempt } from '../models/attendance';
import { DeviceUser, VirtualDevice, deviceState, operLogLines, userFingers } from '../models/device';
import { PushSession, newSession } from '../models/protocol';
import { ActivityLog } from './activity-log.service';
import { AdmsTransport } from './adms-transport.service';
import { AttendanceService } from './attendance.service';
import { DeviceStore } from './device-store.service';
import { FleetService } from './fleet.service';
import { generateAvatar } from '../models/avatar';
import { Factor } from '../models/user';
import { ProtocolSettingsStore } from './protocol-settings.service';
import { UserStore } from './user-store.service';
import { AccessService } from './access.service';
import { AccessEvent } from '../models/access';
import { t } from 'src/app/core/i18n/i18n';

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
  private readonly fleet = inject(FleetService);
  private readonly access = inject(AccessService);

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
  async testConnection(): Promise<{ ok: boolean; text: string }> {
    const r = await this.transport.send({
      serialNumber: 'TEST0000001',
      deviceName: 'Connection test',
      method: 'GET',
      url: '/iclock/cdata?SN=TEST0000001&options=all&pushver=2.4.1&language=69',
      kind: 'Test'
    });
    return r.ok
      ? { ok: true, text: t('Connected — server replied: {reply}', { reply: r.body.split('\n')[0] }) }
      : { ok: false, text: t('Failed ({status}): {reply}', { status: r.status || t('no response'), reply: r.body }) };
  }

  // ---------- engine ----------

  private tick(): void {
    const s = this.settings.settings();
    if (this.settings.movedToBridge && s.mode === 'http') {
      // Users and punches the test server accepted never reached NextIT Bridge: send them again (Bridge skips repeats).
      this.settings.movedToBridge = false;
      const users = this.devices.markEnrollmentsUnsent();
      const logs = this.devices.devices().reduce((n, d) => n + this.attendance.markAllUnsent(d.id), 0);
      if (users + logs > 0) this.activity.add(t('Now sending to NextIT Bridge: {users} enrolled user(s) and {logs} punch(es) that went to the test server are sent again', { users, logs }), 'info');
    }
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
      } else if (
        (this.attendance.pendingLogs(d.id).length > 0 || this.usersToUpload(d).length > 0 || this.access.pendingEvents(d.id).length > 0) &&
        now >= session.nextUploadAt
      ) {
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
      this.activity.add(t('Connected to NextIT Bridge (ADMS handshake)'), 'success', d);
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
      url: `/iclock/getrequest?SN=${encodeURIComponent(d.serialNumber)}&INFO=${encodeURIComponent(this.infoParam(d))}`,
      kind: 'Heartbeat'
    });
    if (!r.ok) {
      this.fail(d, `Heartbeat failed: ${r.status || ''} ${r.body}`.trim());
      return;
    }
    const nowIso = new Date().toISOString();
    this.devices.patch(d.id, { lastHeartbeatAt: nowIso });
    this.patch(d.id, { busy: false, lastHeartbeatOk: nowIso, lastError: undefined });

    // Commands from the server look like "C:123:DATA UPDATE USERINFO ...". Run them, then report the result.
    const commands = r.body
      .split('\n')
      .map((l) => l.trim())
      .filter((l) => l.startsWith('C:'));
    for (const c of commands) {
      const [, id, ...rest] = c.split(':');
      const text = rest.join(':').trim();
      this.activity.add(t('Command received: {command}', { command: text }), 'info', d);
      const { ret, data, after } = this.runCommand(d, text);
      await this.transport.send({
        serialNumber: d.serialNumber,
        deviceName: d.name,
        method: 'POST',
        url: `/iclock/devicecmd?SN=${encodeURIComponent(d.serialNumber)}`,
        kind: 'Command reply',
        body: `ID=${id}&Return=${ret}&CMD=${text.split(' ')[0] || 'UNKNOWN'}` + (data.length ? '\n' + data.join('\n') : '')
      });
      after?.();
    }
  }

  /**
   * What the simulated terminal does with a server command. Returns the result code (0 = done),
   * data lines for the reply, and an action to run after the reply was sent (e.g. reboot).
   */
  private runCommand(d: VirtualDevice, text: string): { ret: number; data: string[]; after?: () => void } {
    const upper = text.toUpperCase();
    if (upper === 'REBOOT') {
      return { ret: 0, data: [], after: () => this.fleet.reboot(this.devices.devices().find((x) => x.id === d.id) ?? d) };
    }
    if (upper === 'INFO') {
      // Standard ZKTeco INFO fields, plus NextIT.* lines that only the simulator sends (its name, location and use).
      return {
        ret: 0,
        data: [
          `~DeviceName=${d.model}`,
          `FWVersion=${d.firmware}`,
          `IPAddress=${d.ipAddress}`,
          `UserCount=${this.counts(d).users}`,
          `FPCount=${this.counts(d).fingers}`,
          `FaceCount=${this.counts(d).faces}`,
          `TransactionCount=${d.bufferUsed}`,
          `~MaxAttLogCount=${d.bufferCapacity}`,
          `NextIT.Name=${d.name}`,
          `NextIT.Location=${d.location}`,
          `NextIT.Type=${d.type}`,
          `NextIT.Direction=${d.direction}`,
          `NextIT.TimeZone=${d.timeZone}`
        ]
      };
    }
    if (upper === 'CHECK') {
      // Upload anything not sent yet straight away.
      return { ret: 0, data: [], after: () => this.patch(d.id, { nextUploadAt: 0, nextActionAt: 0 }) };
    }
    if (upper.startsWith('DATA QUERY ATTLOG')) {
      const n = this.attendance.markAllUnsent(d.id);
      this.activity.add(t('Server asked for all logs again: {count} record(s) will be re-sent', { count: n }), 'info', d);
      return { ret: 0, data: [], after: () => this.patch(d.id, { nextUploadAt: 0, nextActionAt: 0 }) };
    }
    // Access rules and door control from NextIT Bridge (time zones, holidays, user authorizations, door options, open door).
    const accessResult = this.access.applyBridgeCommand(this.devices.getById(d.id) ?? d, text);
    if (accessResult !== null) {
      if (accessResult !== 0) this.activity.add(t('Access command not understood: {command}', { command: text.slice(0, 60) }), 'warning', d);
      return { ret: accessResult, data: [] };
    }
    if (upper.startsWith('DATA UPDATE ') || upper.startsWith('DATA DELETE USERINFO')) {
      return { ret: this.applyUserCommand(d, text), data: [] };
    }
    if (upper.startsWith('SET OPTIONS DATETIME')) {
      return { ret: 0, data: [], after: () => this.fleet.resetClock(this.devices.devices().find((x) => x.id === d.id) ?? d) };
    }
    // Other commands (user and fingerprint updates …) are accepted; they are handled in later versions.
    return { ret: 0, data: [] };
  }

  /** ZKTeco heartbeat INFO: firmware, users, fingerprints, attendance records, IP, FP algorithm, face algorithm, face templates, faces. */
  private infoParam(d: VirtualDevice): string {
    const c = this.counts(d);
    return [d.firmware, c.users, c.fingers, d.bufferUsed, d.ipAddress, 10, 7, 12, c.faces].join(',');
  }

  private counts(d: VirtualDevice): { users: number; fingers: number; faces: number } {
    const users = d.users ?? [];
    return {
      users: users.length,
      fingers: users.reduce((n, u) => n + userFingers(u).length, 0),
      faces: users.filter((u) => u.templates['FACE']).length
    };
  }

  /**
   * DATA UPDATE USERINFO / FINGERTMP / FACE / BIODATA and DATA DELETE USERINFO from NextIT Bridge:
   * change the device's user memory. Returns the ZKTeco result code (0 = done, -1 = bad command).
   */
  private applyUserCommand(d: VirtualDevice, text: string): number {
    const upper = text.toUpperCase();
    // "DATA UPDATE USERINFO PIN=1\tName=…": the fields follow the first three words.
    const rest = text.replace(/^DATA\s+\w+\s+\w+\s*/i, '');
    const f: Record<string, string> = {};
    for (const part of rest.split('\t')) {
      const i = part.indexOf('=');
      if (i > 0) f[part.slice(0, i).trim().toUpperCase()] = part.slice(i + 1).trim();
    }
    const pin = f['PIN'];
    if (!pin) return -1;
    const current = (this.devices.devices().find((x) => x.id === d.id) ?? d).users?.find((u) => u.pin === pin);
    const base: DeviceUser = current ?? { pin, name: '', privilege: 'User', templates: {}, source: 'server', uploaded: true, enrolledAt: new Date().toISOString() };

    if (upper.startsWith('DATA DELETE USERINFO')) {
      this.devices.removeDeviceUser(d.id, pin);
      this.activity.add(t('NextIT Bridge removed user {id} from the device', { id: pin }), 'warning', d);
      // Bridge removed the user from their last device (the user was deleted in Bridge, or removed everywhere):
      // the person is gone from the simulator too.
      const stillOnADevice = this.devices.devices().some((x) => (x.users ?? []).some((u) => u.pin === pin));
      const person = this.users.findByUserId(pin);
      if (!stillOnADevice && person) {
        this.users.remove(person.id);
        this.activity.add(t('User {id} ({name}) is on no device any more and was removed from the simulator', { id: pin, name: person.name }), 'warning', d);
      }
      return 0;
    }
    if (upper.startsWith('DATA UPDATE USERINFO')) {
      this.devices.setDeviceUser(d.id, {
        ...base,
        name: f['NAME'] ?? base.name,
        privilege: f['PRI'] === '14' ? 'Admin' : 'User',
        card: f['CARD'] || undefined,
        password: f['PASSWD'] || undefined,
        uploaded: true
      });
      this.activity.add(`NextIT Bridge ${current ? 'updated' : 'added'} user ${pin}${f['NAME'] ? ' (' + f['NAME'] + ')' : ''}`, 'info', d);
      this.syncPerson(pin, { name: f['NAME'], card: f['CARD'], password: f['PASSWD'] });
      return 0;
    }
    const key = upper.startsWith('DATA UPDATE FINGERTMP') ? `F${f['FID'] ?? '0'}` : upper.startsWith('DATA UPDATE FACE') ? 'FACE' : f['TYPE'] === '8' ? 'PALM' : null;
    const tmp = f['TMP'];
    if (!key || !tmp) return -1;
    this.devices.setDeviceUser(d.id, { ...base, templates: { ...base.templates, [key]: tmp }, uploaded: true });
    this.syncPerson(pin, { factor: key === 'FACE' ? 'Face' : key === 'PALM' ? 'Palm' : 'Fingerprint' });
    return 0;
  }

  /**
   * A user on a device is also a simulator user (who can stand at the devices and punch):
   * create or update that user from what NextIT Bridge sent.
   */
  private syncPerson(pin: string, from: { name?: string; card?: string; password?: string; factor?: Factor }): void {
    const person = this.users.findByUserId(pin);
    if (!person) {
      this.users.create({
        userId: pin,
        name: from.name || `User ${pin}`,
        cardNumber: from.card ?? '',
        password: from.password ?? '',
        biometrics: from.factor ? [from.factor] : [],
        validUntil: '',
        photo: generateAvatar(`${pin}-${from.name ?? ''}`),
        active: true
      });
      return;
    }
    const { id, ...rest } = person;
    const biometrics = from.factor && !rest.biometrics.includes(from.factor) ? [...rest.biometrics, from.factor] : rest.biometrics;
    const next = {
      ...rest,
      name: from.name || rest.name,
      cardNumber: from.card ?? rest.cardNumber,
      password: from.password ?? rest.password,
      biometrics
    };
    if (JSON.stringify(next) !== JSON.stringify(rest)) this.users.update(id, next);
  }

  /** Upload as soon as possible (e.g. right after an enrollment). */
  uploadSoon(deviceId: string): void {
    if (this._sessions()[deviceId]) this.patch(deviceId, { nextUploadAt: 0, nextActionAt: 0 });
  }

  private usersToUpload(d: VirtualDevice): DeviceUser[] {
    return (d.users ?? []).filter((u) => !u.uploaded);
  }

  /** Sends users enrolled on this device (and their templates) as OPERLOG. Returns false when it failed. */
  private async uploadUsers(d: VirtualDevice): Promise<boolean> {
    const users = this.usersToUpload(d);
    if (users.length === 0) return true;
    this.patch(d.id, { busy: true });
    const r = await this.transport.send({
      serialNumber: d.serialNumber,
      deviceName: d.name,
      method: 'POST',
      url: `/iclock/cdata?SN=${encodeURIComponent(d.serialNumber)}&table=OPERLOG&Stamp=${Date.now()}`,
      kind: 'OPERLOG',
      body: users.flatMap((u) => operLogLines(u)).join('\n')
    });
    if (r.ok && /^OK/i.test(r.body.trim())) {
      this.devices.markUsersUploaded(d.id, users.map((u) => u.pin));
      this.patch(d.id, { busy: false, lastError: undefined });
      this.activity.add(t('Uploaded {count} enrolled user(s) to NextIT Bridge', { count: users.length }), 'success', d);
      return true;
    }
    this.fail(d, `OPERLOG upload failed: ${r.status || ''} ${r.body}`.trim(), true);
    return false;
  }

  /** Sends door events (granted, denied, door opened, alarms) as a ZKTeco "rtlog" upload. Returns false when it failed. */
  private async uploadAccessEvents(d: VirtualDevice): Promise<boolean> {
    const events = this.access.pendingEvents(d.id).slice(0, 100);
    if (events.length === 0) return true;
    this.patch(d.id, { busy: true });
    const r = await this.transport.send({
      serialNumber: d.serialNumber,
      deviceName: d.name,
      method: 'POST',
      url: `/iclock/cdata?SN=${encodeURIComponent(d.serialNumber)}&table=rtlog&Stamp=${Date.now()}`,
      kind: 'RTLOG',
      body: events.map((e) => rtLogLine(e)).join('\n')
    });
    if (r.ok && /^OK/i.test(r.body.trim())) {
      this.access.markEventsSent(events.map((e) => e.id));
      this.patch(d.id, { busy: false, lastError: undefined });
      this.activity.add(t('Sent {count} door event(s) to NextIT Bridge', { count: events.length }), 'success', d);
      return true;
    }
    this.fail(d, `rtlog upload failed: ${r.status || ''} ${r.body}`.trim(), true);
    return false;
  }

  private async upload(d: VirtualDevice): Promise<void> {
    if (!(await this.uploadUsers(d))) return;
    if (!(await this.uploadAccessEvents(d))) return;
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
      this.activity.add(t('Uploaded {count} attendance log(s) to NextIT Bridge', { count: batch.length }), 'success', d);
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

/** One ZKTeco rtlog line: time, pin, door (eventaddr), event code, in/out (0 / 1, 2 = none), verify type. */
function rtLogLine(e: AccessEvent): string {
  const io = e.direction === 'In' ? 0 : e.direction === 'Out' ? 1 : 2;
  return [`time=${e.deviceTime}`, `pin=${e.userId || 0}`, 'cardno=0', `eventaddr=${e.doorNumber ?? 0}`, `event=${e.code}`, `inoutstatus=${io}`, 'verifytype=0'].join('\t');
}
