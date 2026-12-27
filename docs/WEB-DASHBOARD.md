# Phone page

A read-only page with the last frame, the six checks, the session, live guiding and the last image. It works on any phone, tablet or computer that can reach the N.I.N.A. computer. It is off until you turn on **Show on phone or tablet**.

Open the address shown under the switch, for example `http://192.168.1.50:18974/`. **Red light** turns the page red and black for use at the telescope.

If it does not open, allow N.I.N.A. through the Windows firewall for private networks. QSM never changes the firewall or the router. The port can be changed in the Expert settings.

## Password

Optional. QSM stores a salted hash, not the password. The connection is not encrypted, so do not open the port to the internet: use a VPN or an HTTPS proxy of your own. See [SECURITY.md](../SECURITY.md).

## Addresses

```text
GET  /
POST /dashboard/login
POST /dashboard/logout
GET  /dashboard/healthz
GET  /dashboard/api/snapshot
GET  /dashboard/api/preview.jpg
```

Nothing can be changed through them. The separate [companion API](OPENASTRO-MOBILE.md) for OpenAstro uses port 18973 and its own token.
