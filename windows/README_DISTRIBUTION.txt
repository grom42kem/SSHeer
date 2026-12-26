SSHeer 1.0.0 for Windows
=========================

SSHeer is a native Windows SSH tunnel for selected applications. It temporarily
points the per-user Windows system proxy (WinINet) at a local router and sends
each selected application's traffic directly or through an SSH SOCKS5 tunnel.

Requirements
------------
- Windows 10 (2004 or newer) or Windows 11, x64.
- OpenSSH Client (ssh.exe), usually installed through Settings > Optional features.
- No .NET runtime is needed: this is a self-contained build.
- No administrator rights are required.

Quick start
-----------
1. Start SSHeer.exe.
2. On "Connection", enter the SSH server address, port and login.
3. On "Applications", select programs and choose "All traffic" or "Listed sites".
4. On "Sites", add domains or IP addresses if any app uses "Listed sites".
5. Press "Connect". Windows will use a temporary local proxy while connected.
6. On disconnect, exit, or the next launch after a crash, the previous proxy
   settings are restored.

Authentication is public-key only. A passphrase-protected key must already be
loaded into the Windows ssh-agent service. The first connection accepts and
saves the host key (StrictHostKeyChecking=accept-new) in
%USERPROFILE%\.ssh\known_hosts.

Settings live in %APPDATA%\SSHeer\config.json. The uninstaller keeps this folder
so your profile and proxy backup are not lost. To remove it manually after
uninstalling, delete %APPDATA%\SSHeer.

Installed version: Start Menu shortcuts are created, a desktop shortcut is
optional, and the uninstaller is available in Settings > Apps or from the
SSHeer Start Menu folder.

Known limitations
-----------------
- Uses the WinINet system proxy; WinHTTP-only services are not redirected.
- UDP, QUIC and ICMP are not tunneled.
- UWP/AppContainer apps cannot use the loopback proxy without CheckNetIsolation.
- The executable is not code-signed, so Windows SmartScreen may warn on first run.

License
-------
MIT License. You may use, copy, modify and distribute the software freely,
including commercially and as part of other products, provided the copyright
and permission notices are retained. The software is provided "AS IS".
See LICENSE.txt in this folder (English MIT License plus a Russian translation).

Links
-----
Source and releases: https://github.com/grom42kem/SSHeer
Windows documentation: https://github.com/grom42kem/SSHeer/tree/main/windows

====================================================================
Русский
====================================================================

SSHeer 1.0.0 для Windows

SSHeer — нативный Windows-инструмент для SSH-туннелирования трафика выбранных
приложений. Он временно направляет системный прокси Windows (WinINet) текущего
пользователя на локальный маршрутизатор и отправляет трафик каждого выбранного
приложения напрямую или через SSH SOCKS5-туннель.

Требования
----------
- Windows 10 (2004 или новее) либо Windows 11, x64.
- Клиент OpenSSH (ssh.exe); обычно устанавливается в «Параметры → Дополнительные
  компоненты».
- .NET устанавливать не нужно: сборка self-contained.
- Права администратора не требуются.

Быстрый старт
-------------
1. Запустите SSHeer.exe.
2. В разделе «Подключение» укажите адрес SSH-сервера, порт и логин.
3. В разделе «Приложения» выберите программы и режим: «Весь трафик» или «Только
   сайты».
4. Если хотя бы одно приложение использует «Только сайты», добавьте домены или
   IP-адреса в разделе «Сайты».
5. Нажмите «Подключить». На время подключения Windows будет использовать
   локальный прокси.
6. При отключении, выходе или следующем запуске после сбоя прежние настройки
   прокси восстанавливаются.

Вход выполняется только по ключу. Ключ с парольной фразой должен быть заранее
добавлен в службу ssh-agent. При первом подключении ключ хоста принимается и
сохраняется (StrictHostKeyChecking=accept-new) в
%USERPROFILE%\.ssh\known_hosts.

Настройки хранятся в %APPDATA%\SSHeer\config.json. Удаление программы не удаляет
эту папку, чтобы не потерять профиль и резервную копию прокси. Если нужно,
удалите %APPDATA%\SSHeer вручную после удаления приложения.

Установленная версия: создаются ярлыки в меню «Пуск», ярлык на рабочем столе —
по желанию; удалить программу можно через «Параметры → Приложения» или из папки
SSHeer в меню «Пуск».

Ограничения
-----------
- Используется системный прокси WinINet; службы, работающие только через
  WinHTTP, не перенаправляются.
- UDP, QUIC и ICMP не туннелируются.
- Приложения UWP/AppContainer не могут обращаться к loopback-прокси без
  CheckNetIsolation.
- Исполняемый файл не подписан, поэтому Windows SmartScreen может предупредить
  при первом запуске.

Лицензия
--------
Лицензия MIT. Программу можно свободно использовать, копировать, изменять и
распространять, в том числе коммерчески и в составе других продуктов, при
сохранении уведомлений об авторских правах и текста разрешения. Программа
предоставляется «как есть». См. LICENSE.txt в этой папке (английский текст MIT
и перевод на русский).

Ссылки
------
Исходники и релизы: https://github.com/grom42kem/SSHeer
Документация для Windows:
https://github.com/grom42kem/SSHeer/tree/main/windows
