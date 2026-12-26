# SSHeer for Windows

[Русский](README_RU.md)

A native Windows port of SSHeer. The app connects to your SSH server with a key, temporarily points the Windows system proxy at a local router, and sends each selected application's traffic either direct or through an SSH SOCKS5 tunnel. Every selected application has its own mode: **All traffic** or **Listed sites only**.

The Windows app is written in C# (.NET 8, WPF). It is a separate project inside this repository; the macOS sources are unchanged.

![SSHeer for Windows, overview](docs/screenshots/overview-ru-light.png)

## Download

Prebuilt packages are published on [GitHub Releases](https://github.com/grom42kem/SSHeer/releases). Version 1.0.0 provides:

- **SSHeer-1.0.0-win-x64-setup.exe** — per-user installer: no administrator rights, Start Menu shortcuts, optional desktop shortcut, uninstaller, and a license-agreement page.
- **SSHeer-1.0.0-win-x64-portable.zip** — extract and run `SSHeer.exe`.
- **SHA256SUMS.txt** — SHA-256 checksums for both packages.
- [RELEASE_NOTES.md](RELEASE_NOTES.md) — release description in English and Russian.

The installer puts the application into `%LOCALAPPDATA%\Programs\SSHeer` (no administrator rights), creates Start Menu shortcuts, offers an optional desktop shortcut, and registers an entry for uninstalling through Settings → Apps. Both packages include `README.txt` with a quick start and `LICENSE.txt` with the bilingual license text.

## Ported features

- **Per-application routing** — All traffic / Listed sites only.
- **Site rules** — exact domains (including the `www` alias), `*.example.com` subdomains, IPv4/IPv6 addresses and CIDR subnets.
- **Live changes** — rules, app selection and modes apply to new connections without restarting SSH.
- **Leak protection** — when the tunnel is down, only traffic that was supposed to use it is blocked (HTTP 403 / SOCKS5 error).
- **Traffic counters** — inbound and outbound bytes for tunneled traffic.
- **Automatic reconnect** with delays 1 → 2 → 4 → 8 → 15 → 30 s, manual Retry, and connect/disconnect commands.
- **English and Russian** — follows the Windows preferred-UI-language list; can be overridden in Settings.
- **Built-in SSH guide** — three tabs with PowerShell commands for the PC, Linux/Windows servers and verification. Windows specifics: `ssh-agent` service, `icacls` key permissions, `curl.exe`.
- **Themes** — System, Light, Dark. System follows the Windows app theme and updates live.
- **System proxy safety** — the previous settings are saved to `proxy-backup.json` and restored on disconnect, on quit, and on the next launch after a crash.
- **Log and recent requests** — SSH, system proxy, routing decisions and statistics.
- **Application discovery** — Start Menu shortcuts, registered App Paths, optional useful Windows tools, and **Add .exe…** for any other program.
- **Styled scroll bars** — slim rounded thumbs that follow the active theme, with hover and drag feedback.
- **Keyboard shortcuts** — `Ctrl+Shift+A` (Applications), `Ctrl+Shift+S` (Sites), `Ctrl+Shift+L` (Log), `Ctrl+Shift+T` (connect / retry / disconnect).

## Requirements

- Windows 10 (2004+) or Windows 11. x64 build; arm64 can be published with the script.
- The **OpenSSH Client** component (`ssh.exe`), normally installed on Windows 10/11. The app looks in `C:\Windows\System32\OpenSSH`, `System32` and `PATH`.
- Building requires the .NET 8 SDK or newer (the projects target `net8.0-windows`).
- A published self-contained `SSHeer.exe` needs no installed .NET.
- **No administrator rights are needed**: the per-user WinINet proxy is changed, and keys stay in the user profile.

## Running

Prebuilt self-contained executable (after publishing):

```
windows\dist\SSHeer-win-x64\SSHeer.exe
```

Or from source:

```powershell
cd windows
dotnet run --project src\SSHeer\SSHeer.csproj
```

Build / publish:

```powershell
cd windows
.\scripts\build.ps1                      # Release build + all tests
.\scripts\publish.ps1 -Runtime win-x64   # self-contained SSHeer.exe in dist\
```

`publish.ps1` creates one self-contained exe (about 139 MB) with .NET and WPF included. Use `.\scripts\publish.ps1 -FrameworkDependent` for a smaller build that relies on the installed .NET Desktop Runtime.

The exe is unsigned, so SmartScreen may warn on first launch.

## Release build

```powershell
cd windows
.\scripts\package-release.ps1
```

The script runs the Release build and all tests, publishes the self-contained exe, creates the portable ZIP and the NSIS installer, and writes the checksums. NSIS 3.10 is downloaded into `.tools/` when needed (network access required). Output:

- `dist\SSHeer-1.0.0-win-x64-portable.zip`
- `dist\SSHeer-1.0.0-win-x64-setup.exe`
- `dist\SHA256SUMS.txt`

Use `-Version`, `-FileVersion`, `-SkipBuild`, `-NsisExe` or `-NsisVersion` to rebuild a release without republishing, or to use an existing NSIS installation. The installer is built from `installer\SSHeer.nsi`; its license page uses `installer\LICENSE.txt` (UTF-8 with BOM, as required by NSIS). See [docs/release-checklist.md](docs/release-checklist.md) for the step-by-step publishing checklist.

### Where data lives

- `%APPDATA%\SSHeer\config.json` — server, login, key path, selected apps and modes, rules, theme and language.
- `%APPDATA%\SSHeer\proxy-backup.json` — temporary backup of the system proxy; removed after a successful restore.
- The log is kept in memory for the current launch.
- Keys, `ssh-agent` state and `%USERPROFILE%\.ssh\known_hosts` stay in `%USERPROFILE%\.ssh`. The app does not copy or modify them, except the normal new-host-key entry made by `ssh`.
- If `%APPDATA%\SSHTunnel` exists and `SSHeer` does not, the old directory is moved automatically.

## How routing works

```
selected application
    │  Windows HTTP / HTTPS / SOCKS system proxy (WinINet)
    ▼
local router 127.0.0.1:<port> ── identifies the owning application
    ├─ app not selected ─────────────────────► direct
    ├─ app mode = All traffic ────────────────► ssh -D SOCKS5 ─► SSH server ─► internet
    ├─ app mode = Listed sites, host matches ─► ssh -D SOCKS5 ─► SSH server ─► internet
    ├─ app mode = Listed sites, no match ─────► direct
    └─ tunnel down + leak protection + expected tunnel traffic ─► blocked
```

The app starts the system `ssh.exe` with a dynamic SOCKS5 forward (`-N -T -D 127.0.0.1:<port>`) and public-key authentication only (`BatchMode`, no password prompt).

The loopback router accepts HTTP, HTTPS CONNECT and SOCKS5. For each incoming connection the owning process is read from the kernel TCP table (`GetExtendedTcpTable`), then browser/Electron helper processes are resolved through the process parent chain. The normal path spawns no helper process. Connections are relayed asynchronously in both directions, so long-lived keep-alive connections do not occupy a bounded worker pool.

For tunneled requests the host name is passed to SOCKS5 and resolved by the SSH server. Direct requests are resolved locally; multiple addresses are tried in parallel.

### Windows system proxy

The app uses per-user WinINet proxy options:

- `ProxyEnable` / `ProxyServer` — `http=127.0.0.1:<port>;https=127.0.0.1:<port>;socks=127.0.0.1:<port>`;
- `ProxyOverride` — `127.0.0.1;localhost;[::1]`;
- PAC and automatic proxy detection are disabled;
- the previous values (including flags, `ProxyServer`, `ProxyOverride` and `AutoConfigURL`) are stored in `proxy-backup.json` and restored exactly.

After writing, the settings are read back through WinINet and verified. If the existing proxy contains credentials (`user@host`), the app refuses to overwrite it.

| App mode | Tunnel available | Tunnel down, leak protection **on** | Tunnel down, leak protection **off** |
|---|---|---|---|
| All traffic | tunnel | **blocked** | direct |
| Listed sites — host matches | tunnel | **blocked** | direct |
| Listed sites — host does not match | direct | direct | direct |

Unselected applications always go direct.

### Rule syntax

- `google.com` covers `google.com` and `www.google.com`; entering the `www` form is the same site.
- `*.google.com` — any subdomain, **not** the apex.
- IP address or CIDR (`10.0.0.0/8`, `2001:db8::/32`).
- Case and a trailing dot are ignored; `*` is supported only as a leading `*.domain`.
- Domains are ASCII; use punycode for internationalized names.

## SSH keys

In the app: **Connection → SSH setup guide**. The “On this PC” tab uses Windows commands:

```powershell
ssh-keygen -t ed25519 -C "you@example.com"

# PowerShell as Administrator
Set-Service ssh-agent -StartupType Automatic
Start-Service ssh-agent

# Normal PowerShell window
ssh-add $env:USERPROFILE\.ssh\id_ed25519

Get-Content $env:USERPROFILE\.ssh\id_ed25519.pub | Set-Clipboard
```

Windows OpenSSH checks the key file ACL itself. If it reports `UNPROTECTED PRIVATE KEY FILE`, the app explains the error and shows:

```powershell
icacls "$env:USERPROFILE\.ssh\id_ed25519" /inheritance:r
icacls "$env:USERPROFILE\.ssh\id_ed25519" /grant:r "$($env:USERNAME):R"
```

A passphrase-protected key must already be added to the `ssh-agent` service; the app never prompts for a passphrase. A new host key is accepted on first connect (`StrictHostKeyChecking=accept-new`) and saved to `%USERPROFILE%\.ssh\known_hosts`.

## Limitations

- This is **not a kernel TUN/VPN client**. It works through the Windows system proxy (WinINet).
- **UDP, QUIC and ICMP are not intercepted.**
- Only TCP connections from apps that use the Windows system proxy are redirected. Apps with their own network stack, games, torrent clients and apps that ignore the system proxy are not covered.
- **WinHTTP** has separate settings; services and apps that use WinHTTP directly rather than WinINet are not redirected.
- Microsoft Store (UWP/AppContainer) apps cannot use a loopback proxy without a `CheckNetIsolation` exemption. They are not listed; Start Menu shortcuts that do not resolve to an `.exe` are skipped.
- An app that was already open may keep old connections and may need a restart after connecting.
- Proxy settings apply to the current user; apps/services running as another account are not covered.
- The Windows app relies on Windows OpenSSH to validate key permissions (the macOS app checks POSIX permissions up front). The app recognizes the OpenSSH error and shows the `icacls` fix.
- If the app is force-killed, the system proxy may stay pointed at a closed local port. The next launch restores the backup; **Restore system proxy** is also available in Settings.
- No SSH password is requested or stored.
- The exe is unsigned; distributing it to other PCs requires your own signing.

## Verification

42 tests in `tests/SSHeer.Tests` cover domain rules, CIDR, the routing matrix, the HTTP parser, the local HTTP/CONNECT/SOCKS5 proxy with a fake SSH SOCKS5 upstream, live rule/selection updates, kill-switch behavior, traffic counters, an 80-connection relay stress test, Windows TCP-table process attribution, WinINet reading, legacy settings migration, SSH config validation, SSH error explanation and language selection.

```powershell
cd windows
dotnet run --project tests\SSHeer.Tests\SSHeer.Tests.csproj -c Release
```

Artifacts:

- [`docs/verification/test-run.txt`](docs/verification/test-run.txt) — 42 tests, all pass.
- [`docs/verification/wininet-roundtrip.txt`](docs/verification/wininet-roundtrip.txt) — real WinINet write and exact restore.
- Manual checks on this machine:
  - Connect enables the system proxy; a failed SSH attempt to `127.0.0.1:22` moves the state to “Reconnecting…” while the proxy and leak protection stay active.
  - Disconnect restores the previous `ProxyEnable`, `ProxyServer`, `ProxyOverride` and removes the backup.
  - Closing the window normally while connected restores the proxy.
  - Force-killing the process leaves the proxy and backup in place; the next launch restores the original settings.
  - UI was exercised in Russian and English, light and dark; selecting an app, changing its mode, adding a rule, notifications and all three guide tabs work;
  - the installer and portable ZIP were checked: silent install/uninstall without elevation, Start Menu shortcuts, HKCU entries, launch of both installed and portable builds, and the bilingual license page. Details are in [`docs/verification.md`](docs/verification.md).

**Not verified:** a successful SSH login and live traffic through the SSH tunnel against a real server — no SSH server and credentials were available in the test environment. The SSH failure/auto-reconnect path, the local proxy with a simulated SOCKS5 upstream, and the real Windows system proxy were verified. Verify your server with the “Test” tab in the SSH guide before relying on it.

Details: [`docs/verification.md`](docs/verification.md).

## Screenshots

Demo profile (`203.0.113.42`, login `alex`, Firefox/Chrome/Telegram, five rules). These are test data; no profile is shipped.

| Overview | Applications |
|---|---|
| ![Overview](docs/screenshots/overview-ru-light.png) | ![Applications](docs/screenshots/apps-ru-light.png) |

| Sites | Connection |
|---|---|
| ![Sites](docs/screenshots/sites-ru-light.png) | ![Connection](docs/screenshots/connection-ru-light.png) |

| Settings | SSH guide |
|---|---|
| ![Settings](docs/screenshots/settings-ru-light.png) | ![Guide](docs/screenshots/guide-ru.png) |

Log:

![Log](docs/screenshots/logs-ru-light.png)

Dark theme, English UI:

![Overview, dark theme](docs/screenshots/overview-en-dark.png)

## Repository layout

- `src/SSHeer.Core/` — models, rules, routing policy, HTTP parser, local proxy, SSH manager, WinINet, app attribution, application discovery, localization.
- `src/SSHeer/` — WPF UI, application model, themes, pages, SSH guide, notices, icon.
- `tests/SSHeer.Tests/` — console runner and 42 tests.
- `installer/` — NSIS installer script and the license shown by its license page.
- `scripts/` — `build.ps1`, `publish.ps1`, `package-release.ps1`, `make_icon.py`.
- `README_DISTRIBUTION.txt` — quick start bundled in the installer and portable archive.
- `RELEASE_NOTES.md` — bilingual release description.
- `docs/` — screenshots and verification artifacts.

## Building the icon

`src/SSHeer/Assets/app.ico` was generated from the macOS `Resources/AppIcon.iconset` PNGs. The script crops the transparent padding around the artwork and produces 16, 20, 24, 32, 40, 48, 64, 128 and 256 px frames, so the icon looks right in Explorer, the title bar and on the taskbar. To rebuild it:

```powershell
python scripts\make_icon.py
```

Pillow is required.

## License

This project is distributed under the **MIT License**: you may use, copy, modify and distribute it freely, including commercially and as part of other products. See [LICENSE](../LICENSE) and the Russian translation in [LICENSE_RU.md](../LICENSE_RU.md).
