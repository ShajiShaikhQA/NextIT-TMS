# Mock ADMS server

A tiny stand-in for the NextIT middleware's ADMS (ZKTeco Push) endpoint, for testing the device simulator before the middleware exists. Node.js only, no packages to install.

```bash
node tools/mock-adms/server.mjs                      # port 8081
node tools/mock-adms/server.mjs --port 9000 --fail 20 # 20% of requests fail (tests resend)
node tools/mock-adms/server.mjs --command "DATA QUERY ATTLOG"  # send a command on next heartbeat
```

Then in the simulator: **Protocol → HTTP server → `http://localhost:8081` → Test**.

| Endpoint | What it does |
| --- | --- |
| `GET /iclock/cdata?SN=…&options=all` | Handshake; replies with Delay, ErrorDelay, TransInterval … |
| `POST /iclock/cdata?SN=…&table=ATTLOG` | Stores attendance records, replies `OK: n` |
| `POST /iclock/fdata?SN=…&table=ATTPHOTO` | Saves the JPEG to `received/photos/` |
| `GET /iclock/getrequest?SN=…` | Heartbeat; replies `OK` or queued commands |
| `POST /iclock/devicecmd?SN=…` | Command results |
| `GET /` | Web page with devices and the last 50 records |

Received records are appended to `received/attlog.csv` (git-ignored).
