# SSHeer for Windows 1.0.0

## English

SSHeer is now available for Windows 10 and Windows 11 (x64). This is the first
public Windows release: a native C#/.NET 8 WPF port of the macOS app, rewritten
for the Windows system proxy (WinINet), Windows OpenSSH and Windows application
discovery. The macOS sources are unchanged.

### Downloads

- **SSHeer-1.0.0-win-x64-setup.exe** — per-user installer. It does not require
  administrator rights, installs to `%LOCALAPPDATA%\Programs\SSHeer`, creates
  Start Menu shortcuts and an optional desktop shortcut, and adds an uninstaller.
  The license agreement is shown before installation.
- **SSHeer-1.0.0-win-x64-portable.zip** — extract and run `SSHeer.exe`. No
  installation and no .NET runtime are needed.
- **SHA256SUMS.txt** — SHA-256 checksums for both downloads.

### Highlights

- **Per-application routing** — each selected application uses either **All
  traffic** or **Listed sites only**.
- **Site rules** — exact domains (including `www`), `*.example.com` subdomains,
  IPv4/IPv6 addresses and CIDR subnets.
- **Live changes** — rules, app selection and routing modes apply to new
  connections without restarting SSH.
- **Leak protection, traffic counters, automatic reconnect** with 1 → 2 → 4 →
  8 → 15 → 30 s backoff, and a detailed log.
- **Russian and English** interface, with System / Light / Dark themes.
- **SSH setup guide** with PowerShell, `ssh-agent` and `icacls` instructions.
- **Windows-native packaging** — self-contained x64 build, installer and
  portable ZIP.
- **UI polish** — rounded status tiles, segmented log filters, level colour
  bars, custom theme-aware scroll bars, a taskbar icon that matches other
  applications, and fixed spacing between section icons and their labels.

### Requirements and installation

- Windows 10 (2004 or newer) or Windows 11, x64.
- **OpenSSH Client** (`ssh.exe`), available through Windows Optional Features.
- No .NET installation is required; the executable is self-contained.
- Public-key authentication only. A passphrase-protected key must be loaded
  into the Windows `ssh-agent` service.
- Settings are stored in `%APPDATA%\SSHeer\config.json`. Uninstalling keeps
  this folder so that the profile and proxy backup are not lost.

Run the installer and follow the wizard, or unzip the portable archive and start
`SSHeer.exe`. The first connection accepts a new host key and saves it in
`%USERPROFILE%\.ssh\known_hosts`.

### Known limitations

- This is a system-proxy app, not a kernel TUN/VPN: only applications using the
  per-user WinINet proxy are redirected. WinHTTP-only services are not covered.
- UDP, QUIC and ICMP are not tunneled.
- UWP/AppContainer applications cannot use the loopback proxy without
  `CheckNetIsolation`.
- The executable and installer are not code-signed, so Windows SmartScreen may
  warn on first launch. Verify the downloads with `SHA256SUMS.txt`.

### License

MIT License. You may use, copy, modify and distribute SSHeer freely, including
commercially and as part of other products, provided the copyright and
permission notices are retained. The software is provided “as is”, without
warranty. See [`LICENSE`](https://github.com/grom42kem/SSHeer/blob/main/LICENSE)
and the [Russian translation](https://github.com/grom42kem/SSHeer/blob/main/LICENSE_RU.md).

### Links

- Source and releases: <https://github.com/grom42kem/SSHeer>
- Windows documentation: <https://github.com/grom42kem/SSHeer/tree/main/windows>
- Windows release tag: [`windows-v1.0.0`](https://github.com/grom42kem/SSHeer/releases/tag/windows-v1.0.0)

---

## Русский

SSHeer теперь доступен для Windows 10 и Windows 11 (x64). Это первый публичный
релиз Windows-версии: нативный порт macOS-приложения на C#/.NET 8 WPF,
адаптированный под системный прокси Windows (WinINet), Windows OpenSSH и поиск
приложений Windows. Исходники macOS-версии не изменялись.

### Скачать

- **SSHeer-1.0.0-win-x64-setup.exe** — установщик для текущего пользователя.
  Права администратора не требуются; программа устанавливается в
  `%LOCALAPPDATA%\Programs\SSHeer`, создаёт ярлыки в меню «Пуск», предлагает
  ярлык на рабочем столе и добавляет деинсталлятор. Перед установкой показывается
  лицензионное соглашение.
- **SSHeer-1.0.0-win-x64-portable.zip** — распакуйте и запустите `SSHeer.exe`.
  Установка и .NET не нужны.
- **SHA256SUMS.txt** — контрольные суммы SHA-256 для обеих загрузок.

### Возможности

- **Маршрут для каждого приложения** — «Весь трафик» или «Только сайты из
  списка».
- **Правила сайтов** — точные домены (включая `www`), поддомены
  `*.example.com`, IPv4/IPv6-адреса и CIDR-подсети.
- **Изменения на лету** — правила, выбор приложений и режимы применяются к новым
  соединениям без перезапуска SSH.
- **Защита от утечек, счётчики трафика, автопереподключение** с паузами
  1 → 2 → 4 → 8 → 15 → 30 с и подробный журнал.
- **Русский и английский интерфейс**, темы «Системная», «Светлая» и «Тёмная».
- **Встроенная инструкция по SSH** с командами PowerShell, настройкой
  `ssh-agent` и прав через `icacls`.
- **Windows-сборка** — self-contained x64, установщик и портативный ZIP.
- **Доработки интерфейса** — скруглённые статусные плитки, сегментированные
  фильтры журнала, цветные полосы уровня, собственные полосы прокрутки с учётом
  темы, иконка на панели задач, как у соседних приложений, и исправленный отступ
  между иконками и заголовками разделов.

### Требования и установка

- Windows 10 (2004 или новее) или Windows 11, x64.
- **Клиент OpenSSH** (`ssh.exe`) — компонент Windows «Клиент OpenSSH».
- .NET устанавливать не нужно: исполняемый файл self-contained.
- Вход только по ключу. Ключ с парольной фразой должен быть заранее добавлен в
  службу `ssh-agent`.
- Настройки хранятся в `%APPDATA%\SSHeer\config.json`. При удалении программы
  эта папка сохраняется, чтобы не потерять профиль и резервную копию прокси.

Запустите установщик и следуйте мастеру либо распакуйте портативный архив и
запустите `SSHeer.exe`. При первом подключении ключ хоста принимается и
сохраняется в `%USERPROFILE%\.ssh\known_hosts`.

### Ограничения

- Это приложение системного прокси, а не ядерный TUN/VPN: перенаправляются
  только приложения, использующие прокси WinINet текущего пользователя. Службы
  и программы, работающие только через WinHTTP, не покрываются.
- UDP, QUIC и ICMP не туннелируются.
- Приложения UWP/AppContainer не могут обращаться к loopback-прокси без
  `CheckNetIsolation`.
- Исполняемый файл и установщик не подписаны, поэтому Windows SmartScreen может
  предупредить при первом запуске. Проверяйте загрузки по `SHA256SUMS.txt`.

### Лицензия

Лицензия MIT. Программу можно свободно использовать, копировать, изменять и
распространять, в том числе коммерчески и в составе других продуктов, при
сохранении уведомлений об авторских правах и текста разрешения. Программа
предоставляется «как есть», без гарантий. См.
[`LICENSE`](https://github.com/grom42kem/SSHeer/blob/main/LICENSE) и
[русский перевод](https://github.com/grom42kem/SSHeer/blob/main/LICENSE_RU.md).

### Ссылки

- Исходники и релизы: <https://github.com/grom42kem/SSHeer>
- Документация для Windows: <https://github.com/grom42kem/SSHeer/tree/main/windows>
- Тег Windows-релиза: [`windows-v1.0.0`](https://github.com/grom42kem/SSHeer/releases/tag/windows-v1.0.0)
