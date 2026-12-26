# Windows verification

Date: 26 December 2026. Machine: Windows 11 (build 26300), .NET SDK 8/9/10 installed, OpenSSH_for_Windows 9.5p2, NSIS 3.10.

## Automated tests

Command:

```powershell
cd windows
dotnet run --project tests\SSHeer.Tests\SSHeer.Tests.csproj -c Release
```

Result: **42 tests, 42 passed** (see [`verification/test-run.txt`](verification/test-run.txt)).

The tests cover:

- domain normalization/matching, `www` aliases, wildcards, IPv4/IPv6 and CIDR rules, invalid rules;
- the per-app routing decision matrix, kill switch and live policy updates;
- HTTP proxy request parsing and rewriting;
- loopback HTTP forward, HTTPS CONNECT and SOCKS5 proxy with a fake SSH SOCKS5 upstream;
- owner-PID attribution through the Windows TCP table (`GetExtendedTcpTable`);
- live rule and app-selection updates, traffic accounting and the 80-connection relay test;
- WinINet option reading, proxy backup/restore logic (fake backend), exact restore verification and failed-restore backup retention;
- Windows-specific SSH key ACL message, SSH config validation and `~` expansion;
- legacy settings migration, settings round trip and language selection/fallback;
- discovery of the optional Windows `curl.exe` tool.

## Real WinINet write/restore

Command:

```powershell
dotnet run --project tests\SSHeer.Tests\SSHeer.Tests.csproj -c Release -- --wininet-roundtrip
```

Artifact: [`verification/wininet-roundtrip.txt`](verification/wininet-roundtrip.txt).

Before (the machine's original state):

```
flags=0x1 proxy='192.168.50.10:8080' bypass='' pac=''
```

Applied by `SystemProxyManager.Apply`:

```
flags=0x3 proxy='http=127.0.0.1:45999;https=127.0.0.1:45999;socks=127.0.0.1:45999' bypass='127.0.0.1;localhost;[::1]' pac=''
```

After `RestoreFromBackup`:

```
flags=0x1 proxy='192.168.50.10:8080' bypass='' pac=''
RESTORED_EXACT=true
```

The registry values (`ProxyEnable`, `ProxyServer`, `ProxyOverride`, `AutoConfigURL`) were also checked independently and were identical to the original state.

## Manual application checks

Performed with the WPF app (Debug and Release builds and the published self-contained `SSHeer.exe`):

1. **Connect with an unreachable SSH server.** Host `127.0.0.1`, user `test`, one selected app in Listed-sites mode, rule `example.com`.
   - The app applied the WinINet proxy (`ProxyEnable=1`, `ProxyServer` pointing at the local loopback port, `ProxyOverride=127.0.0.1;localhost;[::1]`).
   - The SSH child exited with a connection error; the UI entered “Reconnecting…” and the system proxy stayed active.
   - `proxy-backup.json` existed during the session.
2. **Disconnect.** The previous registry values were restored exactly (`ProxyEnable=0`, `ProxyServer=192.168.50.10:8080`, empty override) and `proxy-backup.json` was removed. No `ssh.exe` child remained.
3. **Window close while connected.** The proxy was active; closing the main window normally restored the original registry and removed the backup.
4. **Forced kill and crash recovery.** The process was terminated with `Stop-Process -Force` while the proxy was active; the proxy stayed set and the backup remained. Relaunching the app restored `ProxyEnable=0` and the original `ProxyServer`, and removed the backup.
5. **Validation notice.** Connecting with an empty server field opened the themed notice dialog with “Check the connection settings” / “Open Connection” without changing the proxy.
6. **UI.** Russian and English, light and dark themes; Overview/Connection/Applications/Sites/Log/Settings; selecting an app, switching it to Listed sites, adding a rule, searching for `curl.exe` with system tools enabled, and all three SSH-guide tabs were exercised. After the visual refresh, the theme-aware slim scroll bars were checked in both themes (wheel, thumb drag and track-click paging), together with the rounded status tiles and the segmented log filters. The taskbar button was also checked after the icon update: the window reports a 32x32 HICON for both small and large icons, and the icon matches the size of neighbouring taskbar buttons. The section-label icon/text spacing fix was verified on Overview, Sites, Connection, Settings and in the SSH guide.
7. **Screenshots.** The images in `docs/screenshots/` use a temporary demo profile (`203.0.113.42`, login `alex`, Firefox/Chrome/Telegram, five rules). The final captures were made with the published Release executable after the spacing fix. The profile was removed after capture.

## Release packaging

Command:

```powershell
cd windows
.\scripts\package-release.ps1
```

Outputs:

- `dist\SSHeer-1.0.0-win-x64-portable.zip` — 58.0 MB.
- `dist\SSHeer-1.0.0-win-x64-setup.exe` — 42.9 MB.
- `dist\SHA256SUMS.txt` — both hashes matched the generated files.

Checks performed:

- **Installer language.** On Russian Windows the installer automatically opened in Russian (no language dialog); `$LANGUAGE` is selected in `.onInit`. The bilingual license page displayed both languages correctly after saving `installer\LICENSE.txt` as UTF-8 with BOM. Subtitle and page text were verified visually — see [`screenshots/installer-license-ru.png`](screenshots/installer-license-ru.png).
- **Components page.** The rich components list showed the required `SSHeer` component checked and the optional `Ярлык на рабочем столе` component unchecked — see [`screenshots/installer-components-ru.png`](screenshots/installer-components-ru.png).
- **Silent install.** `SSHeer-1.0.0-win-x64-setup.exe /S /D=%TEMP%\ssheer-install-test\SSHeer` exited with code 0 without elevation. It installed `SSHeer.exe`, `LICENSE.txt`, `README.txt` and `uninstall.exe`, created `SSHeer.lnk` and `Удалить SSHeer.lnk` in the Start Menu folder, and wrote the per-user HKCU uninstall entry (`DisplayName`, `DisplayVersion`, `Publisher`, `InstallLocation`, `DisplayIcon`, `UninstallString`, `QuietUninstallString`, `NoModify`, `NoRepair`). The optional desktop shortcut is off by default and was not created.
- **Installed application.** The installed `SSHeer.exe` launched and its SHA-256 matched the published executable.
- **Silent uninstall.** `uninstall.exe /S` removed the application files, the Start Menu folder and both HKCU keys. `%APPDATA%\SSHeer` was intentionally left in place.
- **Portable ZIP.** Extracted to a clean folder; the archive contains one `SSHeer-1.0.0-portable\` folder with `SSHeer.exe`, `README.txt` and `LICENSE.txt`. The extracted application launched; both archive SHA-256 values matched `SHA256SUMS.txt`.

## Not verified

A **successful** SSH authentication and live traffic through `ssh -D` were not exercised: no reachable SSH server and credentials were available in the test environment. The SSH spawn/readiness/exit timeouts, error explanation, reconnect backoff and the local proxy with a simulated SOCKS5 upstream were verified. The SSH command line matches the macOS version and uses the Windows OpenSSH client.
