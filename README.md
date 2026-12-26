# SSHeer for macOS

**English** · [Русский](README_RU.md)

A native macOS app that connects to your SSH server with a key, routes traffic per application, and lets each application use either **all traffic through the tunnel** or **only sites from a shared list**.

![SSHeer overview, light theme](docs/screenshots/overview-en-light.png)

The app is built for macOS 14+, uses only system tools (`/usr/bin/ssh` and `/usr/sbin/networksetup`), and has no third-party runtime dependencies.

> **Windows version:** a native C#/.NET 8 WPF port lives in [`windows/`](windows/README.md) ([Russian](windows/README_RU.md)). It keeps the same per-app routing, site rules, leak protection, themes, languages and SSH guide, adapted to the Windows system proxy (WinINet), Windows OpenSSH and Windows application discovery. The macOS sources in this repository are unchanged. Prebuilt Windows packages (installer and portable ZIP) are published on [GitHub Releases](https://github.com/grom42kem/SSHeer/releases).

## Features

- **Per-application routing.** Every selected application has its own mode:
  - **All traffic** — every proxied request from the app goes through the tunnel.
  - **Listed sites** — only matching sites from the shared list go through the tunnel; everything else from that app goes direct.
- **Site rules** — exact domains (`example.com`, which also covers `www.example.com`), wildcards (`*.google.com`), IP addresses and IPv4/IPv6 CIDR subnets.
- **Live changes** — rules, app selection and an app's routing mode apply immediately to new connections, with no SSH reconnect.
- **Leak protection** — when the SSH tunnel is unavailable, only traffic that was supposed to use it is blocked. In Listed sites mode only the listed sites are blocked; unlisted sites keep working directly. In All traffic mode the whole selected app is blocked.
- **Traffic counters** — Inbound and Outbound byte totals for tunnel-routed traffic (see the definition below).
- **Automatic reconnect** with a growing delay (1 → 2 → 4 → 8 → 15 → 30 s), manual Retry, and a menu-bar command menu.
- **English and Russian** — follows the macOS language at launch; if the system language is neither, English is used. A manual override is available in Settings.
- **Built-in SSH key guide** with copyable commands for this Mac, the remote server and verification.
- **Themes** — System, Light and Dark. Changes apply immediately.
- **Proxy safety** — the existing macOS HTTP / HTTPS / SOCKS proxy configuration is saved and restored on disconnect, on quit, and on the next launch after a crash.
- **Log** of SSH, system proxy and routing events; recent requests and statistics on Overview.

## Quick start

1. Open **SSHeer** from `/Applications` (the built app is also in `build/`, and a zip is in `dist/` when present).
2. Read the in-app **SSH setup guide** if you do not have key access yet: **Connection → SSH setup guide**. On first launch with an empty server field, an info banner offers the same guide.
3. In **Connection**, enter the server IP/hostname, SSH port (22 by default) and login.  
   - Leave **Private key** empty to use `ssh-agent`, `~/.ssh/config` and the default keys from `~/.ssh` (`id_rsa`, `id_ed25519`, etc.).
   - Or press **Choose…** and pick the private key file. The key stays on this Mac.
   - A passphrase-protected key must already be loaded into `ssh-agent`; the app never prompts for a passphrase.
4. In **Applications**, enable one or more applications and choose a route for each one: **All traffic** or **Listed sites**.
5. In **Sites**, add domains/IPs if any application uses **Listed sites** mode. Rules can be added or removed while connected.
6. Press **Connect** on Overview or in the sidebar.

On first connection a new host key is accepted and written to `~/.ssh/known_hosts` (TOFU). If a saved host key changes, SSH stops.

## How routing works

```
selected app
    │  macOS system HTTP / HTTPS / SOCKS proxy
    ▼
local router 127.0.0.1:<port> ── identifies the owning application
    ├─ app not selected ─────────────────────► direct
    ├─ app mode = All traffic ────────────────► ssh -D SOCKS5 ─► SSH server ─► internet
    ├─ app mode = Listed sites, host matches ─► ssh -D SOCKS5 ─► SSH server ─► internet
    ├─ app mode = Listed sites, no match ─────► direct
    └─ tunnel down + leak protection + expected tunnel traffic ─► blocked (HTTP 403 / SOCKS5 error)
```

The app starts the system `/usr/bin/ssh` with a dynamic SOCKS5 forward (`-N -T -D 127.0.0.1:<port>`) using public-key authentication only (`BatchMode`, no password prompt).

The loopback router accepts HTTP, HTTPS CONNECT and SOCKS5. For each incoming connection it reads the owning application directly from the kernel socket tables (`libproc`, with `lsof` as a fallback) and then resolves the responsible process (covering Chromium/Electron helpers and browser network processes). No helper process is spawned for the normal path, so a page that opens many parallel connections does not pay a `lsof` launch per connection. The system HTTP, HTTPS and SOCKS proxy settings of the active network service temporarily point to this router.

Each connection is relayed in both directions by one lightweight thread using non-blocking `poll()` I/O. Long-lived browser keep-alive connections therefore do not occupy a bounded pool of workers and cannot stall new connections.

For tunneled requests the hostname is passed to SOCKS5 so the SSH server resolves it; no local DNS lookup is made for those requests. Direct requests are resolved locally. When a direct hostname has several addresses, the router connects to them in parallel and uses the first successful one, so one slow or unreachable CDN address does not delay the whole request.

### Routing decisions per selected application

| App mode | Tunnel available | Tunnel unavailable, leak protection **on** | Tunnel unavailable, leak protection **off** |
|---|---|---|---|
| All traffic | tunnel | **blocked** | direct |
| Listed sites — host matches | tunnel | **blocked** | direct |
| Listed sites — host does not match | direct | direct | direct |

Unselected applications always go direct. Leak protection blocks only traffic that would use the tunnel if it were available.

### About exact and wildcard rules

- `google.com` matches both `google.com` and `www.google.com`.
- Entering the `www` form explicitly (`www.google.com`) is treated as the same site: it also covers the apex.
- `*.google.com` matches any subdomain (`mail.google.com`, `a.b.google.com`), but **not** `google.com` itself. Add the exact entry as well if the apex is needed too.
- Letter case and a trailing dot are ignored.
- `*` is supported only as a leading `*.domain` label; arbitrary masks are not supported.
- IP rules can be an exact address or a CIDR subnet. Domains are ASCII; use punycode (`xn--…`) for internationalized names.

Rule, app and mode changes apply to **new connections**; already established streams are not interrupted and SSH is not restarted.

### Traffic counters

**Inbound** = bytes received by selected applications from upstream through the tunnel (server → Mac → app).  
**Outbound** = bytes sent by selected applications into the tunnel (app → Mac → server).

The counters cover tunneled TCP traffic only and reset for each connection session. The numbers are measured by the local router in user space: they include the forwarded application payload and HTTP response bytes, but not the CONNECT/SOCKS handshake and other proxy framing. Direct traffic and blocked traffic are not added. The UI refreshes the totals several times per second.

### Language

- At launch the app uses the first supported language from the macOS preferred-language list.
- Supported languages are **English** and **Russian**.
- An unsupported system language falls back to **English**.
- You can override the language in **Settings → Appearance → Interface language**; the change applies immediately. For the "System" option, changing the macOS language takes effect on the next app launch.

The UI text, dialogs, routing messages and common error messages are localized. OpenSSH's own diagnostic lines stay in English because the app runs `ssh` with `LC_ALL=C`.

## SSH key setup (short reference)

The complete step-by-step instructions with copy buttons are in the app: **Connection → SSH setup guide**.

![SSH setup guide on this Mac](docs/screenshots/guide-en.png)

On the Mac (if you do not already have a key):

```bash
ssh-keygen -t ed25519 -C "you@example.com"
ssh-add --apple-use-keychain ~/.ssh/id_ed25519
pbcopy < ~/.ssh/id_ed25519.pub
chmod 700 ~/.ssh
chmod 600 ~/.ssh/id_ed25519
chmod 644 ~/.ssh/id_ed25519.pub
```

On the server, as the login user:

```bash
mkdir -p ~/.ssh
chmod 700 ~/.ssh
touch ~/.ssh/authorized_keys
chmod 600 ~/.ssh/authorized_keys
echo 'ssh-ed25519 AAAA... you@example.com' >> ~/.ssh/authorized_keys
```

In `/etc/ssh/sshd_config` (also check `/etc/ssh/sshd_config.d/*.conf` on Ubuntu):

```
PubkeyAuthentication yes
AuthorizedKeysFile .ssh/authorized_keys
PasswordAuthentication no
PermitRootLogin no
```

Validate and reload only after key login already works; keep an existing session open until verified:

```bash
sudo sshd -t
sudo systemctl reload ssh    # Debian / Ubuntu
sudo systemctl reload sshd   # Fedora / RHEL
```

Make sure the firewall or cloud security group allows TCP 22 (or your chosen port). On SELinux systems run `restorecon -Rv ~/.ssh`. The home directory must not be writable by group/others (`chmod 755 ~`).

Then check from the Mac:

```bash
ssh -p 22 -i ~/.ssh/id_ed25519 -o IdentitiesOnly=yes user@SERVER_IP
```

The in-app guide also contains SSH-agent checks, a manual SOCKS5 test and a troubleshooting section.

![SSH setup guide, server tab](docs/screenshots/guide-en-server.png)

## Limitations

This is **not a kernel TUN/VPN client**. It works through the macOS system proxy:

- Only TCP connections from applications that use the macOS system HTTP/HTTPS/SOCKS proxy are redirected. Most browsers and apps built on URLSession/CFNetwork do; games, torrent clients, applications with their own network stack and applications that ignore the system proxy do not.
- **UDP, QUIC and ICMP are not intercepted** and do not go through the tunnel.
- An application that was already open may need a restart after connecting because it may keep old connections.
- Proxy settings are applied to the active network service (Wi‑Fi/Ethernet) at connect time. Reconnect after switching networks.
- If the selected service already has a password-protected proxy enabled, the app refuses to overwrite it rather than risk losing credentials.
- SSH login is key-only. A passphrase-protected key must be in `ssh-agent`; the app does not store passwords.
- If the app is killed with `kill -9`, the system proxy may remain pointed at a closed local port. The next launch restores the backup; there is also **Restore system proxy** in Settings.
- The app is built locally and ad-hoc signed. It is not notarized by Apple or intended for the App Store. Distribution to other Macs requires Developer ID signing and notarization.
- This is not a replacement for a correctly configured SSH server. See the in-app guide for server-side setup and file permissions.

These limitations are also shown in the app's Applications, Sites and Settings screens.

## Screenshots

English, light theme:

| Overview | Applications (per-app modes) |
|---|---|
| ![Overview](docs/screenshots/overview-en-light.png) | ![Applications](docs/screenshots/apps-en-light.png) |

| Sites | Connection |
|---|---|
| ![Sites](docs/screenshots/sites-en-light.png) | ![Connection](docs/screenshots/connection-en-light.png) |

| Settings (themes and language) | SSH setup guide |
|---|---|
| ![Settings](docs/screenshots/settings-en-light.png) | ![SSH guide](docs/screenshots/guide-en.png) |

Dark theme:

![Overview, dark theme](docs/screenshots/overview-en-dark.png)

The screenshots use a demo profile (`203.0.113.42`, login `alex`, Chrome/Safari/Telegram, five rules). It is only test data and is not written to the user's profile.

## Where data lives

- `~/Library/Application Support/SSHeer/config.json` — server, login, key path, selected applications with their routing modes, rules, theme and language.
- `~/Library/Application Support/SSHeer/proxy-backup.json` — temporary backup of the system proxy during a session; removed after a successful restore.
- The log is kept in memory for the current launch.
- Keys, `ssh-agent` state and `~/.ssh/known_hosts` stay in `~/.ssh`. The app does not copy or modify them, except the normal new-host-key entry made by `ssh`.

On the first launch after the rename, the old `~/Library/Application Support/SSHTunnel` directory is moved to `SSHeer` automatically, so the existing profile is kept.

Settings from the first version are migrated: when no per-app mode exists, the old global mode is applied to the selected applications.

## Build and test

Requirements: macOS 14+, Xcode Command Line Tools (Swift 5.10+). No third-party Swift packages.

```bash
./scripts/build_app.sh
open "build/SSHeer.app"
```

The script builds the release binary, copies `Info.plist`, the icon and both localization resources (`en.lproj`, `ru.lproj`), and signs the bundle ad-hoc. To install into `/Applications`:

```bash
ditto "build/SSHeer.app" "/Applications/SSHeer.app"
```

The icon is already generated (`Resources/AppIcon.icns`). To recreate it, use `scripts/make_icon.py` (needs Pillow and numpy) and `iconutil`.

The styled release disk image is built with:

```bash
./scripts/make_dmg.sh
```

It uses the custom background in `Resources/dmg/` (recreate it with `scripts/make_dmg_background.py`) and writes `release/SSHeer-<version>/SSHeer-<version>.dmg`. Finder is used to store the window size, icon positions and background image in the image's `.DS_Store`.

```bash
swift test
```

36 tests cover domain rules, CIDR, the per-app routing decision matrix, HTTP/CONNECT parsing, `networksetup` parsing, SSH errors, language selection/fallback, legacy decoding, the loopback HTTP/SOCKS5 proxy with a fake SSH SOCKS5 upstream, live rule/mode/selection updates, kill-switch behavior, traffic byte counters and an 80-connection relay stress test. The last run is saved in [`docs/verification/swift-test.log`](docs/verification/swift-test.log).

An end-to-end run was performed on this Mac against a temporary local `sshd` at `127.0.0.1:22222` with a temporary host key override, so the user's `known_hosts` was not changed:

- real `ssh -N -D` through the app, proxy applied to the active Wi-Fi service;
- a listed site through the tunnel; an unlisted site direct;
- adding a domain **while connected** changes the route without reconnecting (the `ssh` child PID stays the same);
- switching the selected `curl` app between **All traffic** and **Listed sites** applies live to new connections;
- after terminating the SSH child, listed sites get HTTP 403 / SOCKS5 refusal while an unlisted site still opens directly;
- Retry restores the tunnel; disconnecting restores the exact previous proxy configuration and clears the backup;
- a Python process using the **real macOS system proxy** (no explicit `--proxy`) is attributed to the selected Python helper and goes through the tunnel;
- killing/quitting the app while connected still restores the system proxy.

Artifacts: [`docs/verification/full-e2e.json`](docs/verification/full-e2e.json) (15 checks, all `true`) and [`docs/verification/quit-while-connected.json`](docs/verification/quit-while-connected.json). The temporary sshd, test keys and helper files were removed after verification.

## Repository layout

- `Sources/TunnelCore/` — domain rules, routing policy, HTTP/SOCKS5 proxy, SSH manager, system proxy manager, app attribution, localization primitives.
- `Sources/SSHeer/` — SwiftUI interface, application model, themes, SSH guide, app discovery.
- `Tests/TunnelCoreTests/` — unit and integration tests.
- `scripts/` — app bundle build and icon generation.
- `Resources/` — `Info.plist`, app icon, `en.lproj` and `ru.lproj` localization tables.
- `docs/` — localized screenshots and verification artifacts.

Tested on macOS 27.2.1, Apple Silicon (arm64), 25 December 2026.

## License

SSHeer is distributed under the **MIT License**: you may use, copy, modify and distribute it freely, including commercially and as part of other products, provided the copyright and permission notices are retained. See [LICENSE](LICENSE) and the Russian translation in [LICENSE_RU.md](LICENSE_RU.md).

[Русская версия README](README_RU.md)
