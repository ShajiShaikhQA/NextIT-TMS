#!/usr/bin/env node
/**
 * Mock ADMS server for the NextIT device simulator.
 *
 * Answers the ZKTeco Push (ADMS) endpoints the way the real middleware will, and
 * prints/keeps everything it receives, so the simulator can be tested before the
 * middleware exists. No dependencies.
 *
 *   node tools/mock-adms/server.mjs [--port 7082] [--fail 0] [--command "DATA QUERY ATTLOG"]
 *
 *   --port      port to listen on (default 7082)
 *   --fail      % of requests answered with HTTP 503, to test device resends (default 0)
 *   --command   queue one command for every device; sent on its next heartbeat
 *
 * Open http://localhost:7082/ to see what was received.
 * Received data is also written to tools/mock-adms/received/ (attlog.csv and photos/).
 */
import { createServer } from 'node:http';
import { mkdirSync, appendFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const args = Object.fromEntries(
  process.argv.slice(2).reduce((acc, a, i, all) => (a.startsWith('--') ? [...acc, [a.slice(2), all[i + 1]]] : acc), [])
);
const PORT = Number(args.port ?? 7082);
const FAIL = Number(args.fail ?? 0);
const OUT = join(dirname(fileURLToPath(import.meta.url)), 'received');
mkdirSync(join(OUT, 'photos'), { recursive: true });

const devices = new Map(); // SN -> { firstSeen, lastSeen, handshakes, heartbeats, records, photos, pendingCommands: [] }
const records = []; // newest last
let commandId = 1;

const device = (sn) => {
  if (!devices.has(sn)) {
    devices.set(sn, { firstSeen: new Date(), lastSeen: new Date(), handshakes: 0, heartbeats: 0, records: 0, photos: 0, pendingCommands: [] });
    if (args.command) devices.get(sn).pendingCommands.push(args.command);
  }
  const d = devices.get(sn);
  d.lastSeen = new Date();
  return d;
};

const send = (res, status, body) => {
  res.writeHead(status, {
    'Content-Type': 'text/plain',
    'Access-Control-Allow-Origin': '*',
    'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
    'Access-Control-Allow-Headers': 'Content-Type'
  });
  res.end(body);
};

const log = (...m) => console.log(new Date().toISOString().slice(11, 19), ...m);

const readBody = (req) =>
  new Promise((resolve) => {
    const chunks = [];
    req.on('data', (c) => chunks.push(c));
    req.on('end', () => resolve(Buffer.concat(chunks)));
  });

createServer(async (req, res) => {
  const url = new URL(req.url, `http://${req.headers.host}`);
  const sn = url.searchParams.get('SN') ?? '';
  if (req.method === 'OPTIONS') return send(res, 204, '');
  if (url.pathname === '/' || url.pathname === '/index.html') return dashboard(res);

  if (url.pathname.startsWith('/iclock/') && FAIL > 0 && Math.random() * 100 < FAIL) {
    log('503', req.method, url.pathname, sn, '(simulated failure)');
    return send(res, 503, 'Service Unavailable (mock failure)');
  }

  // 1. Handshake: GET /iclock/cdata?SN=…&options=all
  if (url.pathname === '/iclock/cdata' && req.method === 'GET') {
    device(sn).handshakes++;
    log('HANDSHAKE', sn);
    return send(
      res,
      200,
      [
        `GET OPTION FROM: ${sn}`,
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
      ].join('\n') + '\n'
    );
  }

  // 2. Data upload: POST /iclock/cdata?SN=…&table=ATTLOG
  if (url.pathname === '/iclock/cdata' && req.method === 'POST') {
    const table = url.searchParams.get('table');
    const body = (await readBody(req)).toString('utf8');
    const lines = body.split(/\r?\n/).filter((l) => l.trim());
    if (table === 'ATTLOG') {
      for (const line of lines) {
        const [pin, time, status, verify, workcode] = line.split('\t');
        const r = { receivedAt: new Date().toISOString(), sn, pin, time, status, verify, workcode };
        records.push(r);
        appendFileSync(join(OUT, 'attlog.csv'), `${r.receivedAt},${sn},${pin},${time},${status},${verify},${workcode ?? ''}\n`);
      }
      device(sn).records += lines.length;
      log('ATTLOG', sn, `${lines.length} record(s)`);
      lines.forEach((l) => log('   ', l.replace(/\t/g, ' | ')));
    } else {
      log('CDATA', sn, table, `${lines.length} line(s)`);
    }
    return send(res, 200, `OK: ${lines.length}\n`);
  }

  // 3. Photo: POST /iclock/fdata?SN=…&table=ATTPHOTO  (header lines, \0, then JPEG bytes)
  if (url.pathname === '/iclock/fdata' && req.method === 'POST') {
    const buf = await readBody(req);
    const nul = buf.indexOf(0);
    const header = buf.subarray(0, nul < 0 ? 0 : nul).toString('utf8');
    const name = (/PIN=([^\n]+)/.exec(header)?.[1] ?? `photo-${Date.now()}.jpg`).trim();
    if (nul >= 0) writeFileSync(join(OUT, 'photos', `${sn}-${name}`), buf.subarray(nul + 1));
    device(sn).photos++;
    log('ATTPHOTO', sn, name, `${buf.length - nul - 1} bytes`);
    return send(res, 200, 'OK\n');
  }

  // 4. Heartbeat: GET /iclock/getrequest?SN=…  → "OK" or queued commands
  if (url.pathname === '/iclock/getrequest') {
    const d = device(sn);
    d.heartbeats++;
    if (d.pendingCommands.length) {
      const cmds = d.pendingCommands.splice(0).map((c) => `C:${commandId++}:${c}`);
      log('COMMANDS ->', sn, cmds.join(' ; '));
      return send(res, 200, cmds.join('\n') + '\n');
    }
    return send(res, 200, 'OK\n');
  }

  // 5. Command result: POST /iclock/devicecmd?SN=…
  if (url.pathname === '/iclock/devicecmd') {
    const body = (await readBody(req)).toString('utf8');
    log('CMD RESULT', sn, body.trim());
    return send(res, 200, 'OK\n');
  }

  send(res, 404, 'Not found\n');
}).listen(PORT, () => {
  console.log(`Mock ADMS server on http://localhost:${PORT}  (failure rate ${FAIL}%)`);
  console.log(`In the simulator: Protocol → HTTP server → http://localhost:${PORT}`);
});

function dashboard(res) {
  const rows = [...devices.entries()]
    .map(
      ([sn, d]) =>
        `<tr><td>${sn}</td><td>${d.handshakes}</td><td>${d.heartbeats}</td><td>${d.records}</td><td>${d.photos}</td><td>${d.lastSeen.toLocaleTimeString()}</td></tr>`
    )
    .join('');
  const last = records
    .slice(-50)
    .reverse()
    .map((r) => `<tr><td>${r.receivedAt.slice(11, 19)}</td><td>${r.sn}</td><td>${r.pin}</td><td>${r.time}</td><td>${r.status}</td><td>${r.verify}</td></tr>`)
    .join('');
  res.writeHead(200, { 'Content-Type': 'text/html' });
  res.end(`<!doctype html><meta http-equiv="refresh" content="5"><title>Mock ADMS</title>
<style>body{font-family:system-ui;margin:24px}table{border-collapse:collapse;margin-bottom:24px}td,th{border:1px solid #ddd;padding:4px 10px;font-size:14px}th{background:#f3f4f6}</style>
<h2>Mock ADMS server</h2><p>Refreshes every 5 s. Records are also in <code>tools/mock-adms/received/</code>.</p>
<h3>Devices</h3><table><tr><th>Serial</th><th>Handshakes</th><th>Heartbeats</th><th>Records</th><th>Photos</th><th>Last seen</th></tr>${rows || '<tr><td colspan=6>none yet</td></tr>'}</table>
<h3>Last 50 attendance records</h3><table><tr><th>Received</th><th>Serial</th><th>PIN</th><th>Device time</th><th>Status</th><th>Verify</th></tr>${last || '<tr><td colspan=6>none yet</td></tr>'}</table>`);
}
