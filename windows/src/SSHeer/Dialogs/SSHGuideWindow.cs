using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SSHeer.Core;

namespace SSHeer.Dialogs;

public sealed class SSHGuideWindow : Window
{
    private enum GuideTab
    {
        Pc,
        Server,
        Test,
    }

    private readonly Palette _p;
    private readonly Dictionary<GuideTab, (Border Chip, TextBlock Icon, TextBlock Label)> _tabs = new();
    private readonly ContentControl _contentHost = new();
    private GuideTab _tab = GuideTab.Pc;

    public SSHGuideWindow(Palette palette)
    {
        _p = palette;
        Title = L10n.S("Инструкция по SSH", "SSH setup guide");
        Width = 790;
        Height = 680;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = palette.BackgroundBrush;
        FontFamily = Ui.BodyFont;
        Content = BuildLayout();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBarDark(this, palette.Background.R < 80);

        KeyDown += (_, args) =>
        {
            if (args.Key == System.Windows.Input.Key.Escape) Close();
        };
    }

    private FrameworkElement BuildLayout()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = BuildHeader();
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var tabBar = BuildTabBar();
        Grid.SetRow(tabBar, 1);
        root.Children.Add(tabBar);

        var topDivider = Ui.Divider(_p);
        Grid.SetRow(topDivider, 2);
        root.Children.Add(topDivider);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Border
            {
                Padding = new Thickness(24, 20, 24, 20),
                Child = _contentHost,
            },
        };
        Grid.SetRow(scroll, 3);
        root.Children.Add(scroll);

        var footerArea = new StackPanel();
        var footerDivider = Ui.Divider(_p);
        footerArea.Children.Add(footerDivider);
        footerArea.Children.Add(BuildFooter());
        Grid.SetRow(footerArea, 4);
        root.Children.Add(footerArea);

        UpdateTabStyles();
        _contentHost.Content = BuildTabContent();
        return root;
    }

    private FrameworkElement BuildHeader()
    {
        var grid = new Grid { Margin = new Thickness(24, 20, 24, 14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconBox = new Border
        {
            Width = 42,
            Height = 42,
            CornerRadius = new CornerRadius(12),
            Background = _p.Alpha(_p.Accent, 0.11),
            Child = Ui.Icon(Icons.Key, 19, _p.AccentBrush),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 13, 0),
        };
        Grid.SetColumn(iconBox, 0);
        grid.Children.Add(iconBox);

        var texts = new StackPanel();
        texts.Children.Add(Ui.Text(
            L10n.S("SSH-доступ по ключу", "SSH access with a key"),
            22, FontWeights.Bold, _p.TextPrimaryBrush, Ui.DisplayFont));
        var subtitle = Ui.Text(
            L10n.S(
                "Пошаговая настройка этого ПК и удалённого сервера. Приложение использует только ключи и не запрашивает пароль SSH.",
                "Step-by-step setup for this PC and the remote server. The app uses keys only and never asks for an SSH password."),
            12.3, FontWeights.Normal, _p.TextSecondaryBrush, wrap: true, lineHeight: 17);
        subtitle.Margin = new Thickness(0, 4, 0, 0);
        texts.Children.Add(subtitle);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);
        return grid;
    }

    private FrameworkElement BuildTabBar()
    {
        var grid = new Grid { Margin = new Thickness(24, 0, 24, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (tab, icon, title) in new[]
                 {
                     (GuideTab.Pc, Icons.Laptop, L10n.S("На этом ПК", "On this PC")),
                     (GuideTab.Server, Icons.Server, L10n.S("На сервере", "On the server")),
                     (GuideTab.Test, Icons.Check, L10n.S("Проверка", "Test")),
                 })
        {
            var iconBlock = Ui.Icon(icon, 11, _p.TextSecondaryBrush);
            var label = Ui.Text(title, 12.2, FontWeights.SemiBold, _p.TextSecondaryBrush);
            label.Margin = new Thickness(6, 0, 0, 0);
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(iconBlock);
            content.Children.Add(label);
            var chip = new Border
            {
                Child = content,
                Padding = new Thickness(12, 7, 12, 7),
                CornerRadius = new CornerRadius(9),
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(tabs.Children.Count == 0 ? 0 : 6, 0, 0, 0),
            };
            var captured = tab;
            chip.MouseLeftButtonUp += (_, args) =>
            {
                args.Handled = true;
                _tab = captured;
                UpdateTabStyles();
                _contentHost.Content = BuildTabContent();
            };
            _tabs[tab] = (chip, iconBlock, label);
            tabs.Children.Add(chip);
        }
        Grid.SetColumn(tabs, 0);
        grid.Children.Add(tabs);

        var hint = Ui.Text(L10n.S("Примеры для OpenSSH", "OpenSSH examples"), 10.4, FontWeights.Normal,
            _p.TextTertiaryBrush);
        hint.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(hint, 2);
        grid.Children.Add(hint);
        return grid;
    }

    private void UpdateTabStyles()
    {
        foreach (var (tab, parts) in _tabs)
        {
            var selected = tab == _tab;
            parts.Chip.Background = selected ? _p.AccentSoftBrush : Brushes.Transparent;
            parts.Icon.Foreground = selected ? _p.AccentBrush : _p.TextSecondaryBrush;
            parts.Label.Foreground = selected ? _p.AccentBrush : _p.TextSecondaryBrush;
        }
    }

    private FrameworkElement BuildFooter()
    {
        var grid = new Grid { Margin = new Thickness(24, 14, 24, 14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = Ui.Icon(Icons.Shield, 12, _p.SuccessBrush);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 9, 0);
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);

        var text = Ui.Text(
            L10n.S(
                "Приватный ключ и парольная фраза никогда не покидают этот ПК. На сервер отправляется только файл .pub.",
                "The private key and its passphrase never leave this PC. Only the .pub file goes to the server."),
            10.8, FontWeights.Normal, _p.TextSecondaryBrush, wrap: true, lineHeight: 15);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var done = Ui.Button(L10n.S("Готово", "Done"), ButtonKind.Primary, _p, Close);
        done.VerticalAlignment = VerticalAlignment.Center;
        done.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(done, 2);
        grid.Children.Add(done);
        return grid;
    }

    private FrameworkElement BuildTabContent() => _tab switch
    {
        GuideTab.Pc => BuildPcTab(),
        GuideTab.Server => BuildServerTab(),
        _ => BuildTestTab(),
    };

    private FrameworkElement BuildPcTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(GuideNote(
            Icons.Lightbulb,
            L10n.S(
                "Уже есть ключ? Используйте его имя вместо id_ed25519 (например, id_rsa). Если ключ создан с парольной фразой, его нужно добавить в ssh-agent — иначе приложение не сможет запросить пароль.",
                "Already have a key? Use its name instead of id_ed25519 (for example, id_rsa). If the key has a passphrase, add it to ssh-agent first — the app cannot prompt for it."),
            _p.Accent));
        stack.Children.Add(GuideStep("1", L10n.S("Создайте ключ, если его ещё нет", "Create a key if you do not have one"),
            GuideCode("ssh-keygen -t ed25519 -C \"you@example.com\""),
            GuideText(L10n.S(
                "Нажмите Enter, чтобы сохранить ключ в %USERPROFILE%\\.ssh\\id_ed25519. Парольную фразу можно задать здесь же. Публичный ключ — это файл .pub; именно его передают на сервер. Приватный ключ без .pub никому не отправляйте.",
                "Press Enter to save the key to %USERPROFILE%\\.ssh\\id_ed25519. You can set a passphrase here. The .pub file is the public key — that is what you copy to the server. Never share the private key without .pub.")),
            GuideText(L10n.S(
                "Если ssh-keygen не найден, включите компонент «Клиент OpenSSH» в параметрах Windows (Дополнительные компоненты).",
                "If ssh-keygen is not found, enable the “OpenSSH Client” optional feature in Windows settings."))));

        stack.Children.Add(GuideStep("2", L10n.S("Добавьте ключ в ssh-agent", "Add the key to ssh-agent"),
            GuideCode(
                "# PowerShell (Administrator)\n" +
                "Set-Service ssh-agent -StartupType Automatic\n" +
                "Start-Service ssh-agent\n\n" +
                "# Normal PowerShell window\n" +
                "ssh-add $env:USERPROFILE\\.ssh\\id_ed25519"),
            GuideText(L10n.S(
                "На Windows ключ с парольной фразой хранит служба OpenSSH Authentication Agent. После перезагрузки ПК добавьте ключ командой ssh-add ещё раз. Если команды службы отвечают «Отказано в доступе», запустите PowerShell от имени администратора для первых двух строк.",
                "On Windows the OpenSSH Authentication Agent service holds the passphrase-protected key. After a reboot, run ssh-add again. If the service commands report access denied, run PowerShell as administrator for the first two lines."))));

        stack.Children.Add(GuideStep("3", L10n.S("Скопируйте публичный ключ", "Copy the public key"),
            GuideCode("Get-Content $env:USERPROFILE\\.ssh\\id_ed25519.pub | Set-Clipboard"),
            GuideText(L10n.S(
                "В буфере обмена окажется одна строка вида ssh-ed25519 AAAA… you@example.com. Это публичная часть ключа; вставлять её в личные сообщения не нужно, но на свой сервер — можно.",
                "The clipboard now contains one line like ssh-ed25519 AAAA… you@example.com. This is the public half of the key; there is no need to post it publicly, but it is safe to paste it into your own server."))));

        stack.Children.Add(GuideStep("4", L10n.S("Проверьте права и выберите ключ в приложении", "Check permissions and choose the key in the app"),
            GuideCode(
                "icacls \"$env:USERPROFILE\\.ssh\\id_ed25519\" /inheritance:r\n" +
                "icacls \"$env:USERPROFILE\\.ssh\\id_ed25519\" /grant:r \"$($env:USERNAME):R\""),
            GuideText(L10n.S(
                "Windows OpenSSH откажется использовать ключ, который могут читать другие пользователи. Ключ, созданный ssh-keygen, обычно уже имеет правильные права; эти команды исправляют права у скопированного ключа. В разделе «Подключение» нажмите «Выбрать…» и укажите приватный ключ. Или оставьте поле пустым: приложение подхватит ключ из ssh-agent и стандартные ключи из ~/.ssh.",
                "Windows OpenSSH refuses keys that other users can read. A key created by ssh-keygen normally already has the right permissions; these commands fix a copied key. In Connection press “Choose…” and select the private key. Or leave the field empty: the app will use ssh-agent and the default keys in ~/.ssh."))));
        return stack;
    }

    private FrameworkElement BuildServerTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(GuideNote(
            Icons.Terminal,
            L10n.S(
                "Выполняйте команды на сервере под своим обычным логином; sudo используйте только там, где он указан. Настройки sshd применяются к системе, поэтому сохраните текущую сессию открытой, пока не проверите новый вход.",
                "Run the commands on the server as your normal login; use sudo only where shown. sshd changes affect the whole system, so keep your current session open until the new login is verified."),
            _p.Accent));

        stack.Children.Add(GuideStep("1", L10n.S("Установите и запустите OpenSSH-сервер", "Install and start the OpenSSH server"),
            GuideCode(
                "# Debian / Ubuntu\nsudo apt update && sudo apt install -y openssh-server\nsudo systemctl enable --now ssh\n\n" +
                "# Fedora / RHEL\nsudo dnf install -y openssh-server\nsudo systemctl enable --now sshd"),
            GuideText(L10n.S(
                "На Linux-сервере используйте команды выше. Если сервер работает под Windows, включите компонент OpenSSH Server и запустите службу:",
                "On a Linux server use the commands above. If the server runs Windows, enable the OpenSSH Server optional feature and start the service:")),
            GuideCode(
                "# Windows Server (Administrator PowerShell)\n" +
                "Add-WindowsCapability -Online -Name OpenSSH.Server~~~~0.0.1.0\n" +
                "Start-Service sshd\n" +
                "Set-Service -Name sshd -StartupType Automatic")));

        stack.Children.Add(GuideStep("2", L10n.S("Подготовьте каталог ключей", "Prepare the key directory"),
            GuideCode("mkdir -p ~/.ssh\nchmod 700 ~/.ssh\ntouch ~/.ssh/authorized_keys\nchmod 600 ~/.ssh/authorized_keys"),
            GuideText(L10n.S(
                "Эти команды выполняются от имени пользователя, под которым вы будете входить. Файл authorized_keys должен принадлежать этому пользователю.",
                "Run these commands as the user you will log in as. The authorized_keys file must be owned by that user."))));

        stack.Children.Add(GuideStep("3", L10n.S("Добавьте публичный ключ", "Add the public key"),
            GuideCode("echo 'ssh-ed25519 AAAA... you@example.com' >> ~/.ssh/authorized_keys"),
            GuideText(L10n.S(
                "Замените строку в кавычках на одну строку из файла ~/.ssh/id_ed25519.pub на этом ПК. Можно также вставить её вручную в редакторе. Не добавляйте приватный ключ и не меняйте строку ключа.",
                "Replace the quoted value with the single line from ~/.ssh/id_ed25519.pub on this PC. You can paste it manually in an editor too. Do not add the private key or alter the key line."))));

        stack.Children.Add(GuideStep("4", L10n.S("Проверьте настройки sshd", "Check the sshd settings"),
            GuideCode("PubkeyAuthentication yes\nAuthorizedKeysFile .ssh/authorized_keys\nPasswordAuthentication no\nPermitRootLogin no"),
            GuideText(L10n.S(
                "Эти строки должны быть в /etc/ssh/sshd_config. На Ubuntu также проверьте файлы в /etc/ssh/sshd_config.d/ — они могут переопределять значения. Отключайте PasswordAuthentication только после того, как вход по ключу уже работает, и не закрывайте текущую сессию.",
                "These lines belong in /etc/ssh/sshd_config. On Ubuntu also check files in /etc/ssh/sshd_config.d/ — they can override values. Disable PasswordAuthentication only after key login is already working, and do not close your current session.")),
            GuideCode("sudo sshd -t\nsudo systemctl reload ssh    # Debian / Ubuntu\nsudo systemctl reload sshd   # Fedora / RHEL")));

        stack.Children.Add(GuideStep("5", L10n.S("Откройте SSH-порт и проверьте права", "Open the SSH port and check permissions"),
            GuideCode("sudo ufw allow OpenSSH\n# или откройте TCP 22 в группе безопасности облака"),
            GuideText(L10n.S(
                "Домашний каталог не должен быть доступен на запись группе и остальным: chmod 755 ~. Если используется SELinux (Fedora / RHEL), выполните restorecon -Rv ~/.ssh.",
                "The home directory must not be writable by group or others: chmod 755 ~. On SELinux systems (Fedora / RHEL), run restorecon -Rv ~/.ssh."))));
        return stack;
    }

    private FrameworkElement BuildTestTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(GuideStep("1", L10n.S("Проверьте вход с этого ПК", "Test login from this PC"),
            GuideCode("ssh -p 22 -i $env:USERPROFILE\\.ssh\\id_ed25519 -o IdentitiesOnly=yes user@SERVER_IP"),
            GuideText(L10n.S(
                "Пароль не должен запрашиваться. При первом входе подтвердите отпечаток ключа хоста. Приложение использует тот же ключ и тот же known_hosts.",
                "It must not ask for a password. On first login, confirm the host key fingerprint. The app uses the same key and the same known_hosts."))));

        stack.Children.Add(GuideStep("2", L10n.S("Проверьте, что ключ виден агенту", "Check that the agent sees the key"),
            GuideCode("ssh-add -l"),
            GuideText(L10n.S(
                "В списке должна быть строка с вашим ключом. Если агент пуст, вернитесь на вкладку «На этом ПК» и выполните ssh-add.",
                "The list should include a line for your key. If the agent is empty, go back to “On this PC” and run ssh-add."))));

        stack.Children.Add(GuideStep("3", L10n.S("Проверьте SOCKS5-тоннель вручную", "Test the SOCKS5 tunnel manually"),
            GuideCode(
                "ssh -N -D 127.0.0.1:1080 -p 22 -i $env:USERPROFILE\\.ssh\\id_ed25519 `\n" +
                "  -o IdentitiesOnly=yes user@SERVER_IP"),
            GuideText(L10n.S(
                "В другом окне PowerShell запросите сайт через локальный SOCKS5:",
                "In another PowerShell window, request a site through the local SOCKS5 proxy:")),
            GuideCode("curl.exe --socks5-hostname 127.0.0.1:1080 https://example.com/"),
            GuideText(L10n.S(
                "Если получен ответ, нажмите Ctrl+C в первом окне, вернитесь в приложение и нажмите «Подключить». Если нет — посмотрите раздел ниже.",
                "If you get a response, press Ctrl+C in the first window, return to the app and press Connect. If not, see the troubleshooting below."))));

        var trouble = new StackPanel();
        trouble.Children.Add(Ui.SectionLabel("Если не получается", Icons.Wrench, _p));
        trouble.Children.Add(TroubleRow("Permission denied (publickey)",
            L10n.S(
                "Проверьте логин, путь к ключу и строку в authorized_keys. Убедитесь, что в sshd включён PubkeyAuthentication и что вы не указываете чужой ключ.",
                "Check the login, key path and the line in authorized_keys. Make sure PubkeyAuthentication is enabled in sshd and that you are using the right key.")));
        trouble.Children.Add(TroubleRow("UNPROTECTED PRIVATE KEY FILE",
            L10n.S(
                "Windows OpenSSH проверяет права на файл ключа. Выполните команды icacls с вкладки «На этом ПК» или пересоздайте ключ через ssh-keygen.",
                "Windows OpenSSH checks the key file permissions. Run the icacls commands from the “On this PC” tab or recreate the key with ssh-keygen.")));
        trouble.Children.Add(TroubleRow("Host key verification failed",
            L10n.S(
                "Ключ хоста изменился. Не отключайте проверку вслепую: проверьте отпечаток сервера через доверенный канал, затем удалите устаревшую строку командой ssh-keygen -R.",
                "The host key changed. Do not disable verification blindly: confirm the server fingerprint through a trusted channel, then remove the stale entry with ssh-keygen -R.")));
        trouble.Children.Add(TroubleRow("Connection timed out / refused",
            L10n.S(
                "Проверьте адрес, порт, запущен ли sshd, а также firewall или группу безопасности облака.",
                "Check the address and port, whether sshd is running, and the firewall or cloud security group.")));
        trouble.Children.Add(TroubleRow("ssh is not recognized",
            L10n.S(
                "Установите компонент «Клиент OpenSSH» в параметрах Windows или добавьте папку с ssh.exe в PATH. SSHeer тоже сообщает об этом, если ssh не найден.",
                "Install the “OpenSSH Client” optional feature in Windows settings or add the folder with ssh.exe to PATH. SSHeer reports this too when ssh is missing.")));
        var troubleBox = new Border
        {
            Child = trouble,
            Padding = new Thickness(14),
            Background = _p.CardBrush,
            BorderBrush = _p.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13),
            Margin = new Thickness(0, 17, 0, 0),
        };
        stack.Children.Add(troubleBox);
        return stack;
    }

    private Border GuideNote(string icon, string text, Color tint)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var iconTile = Ui.IconTile(icon, tint, _p, 24, 12, 7);
        iconTile.VerticalAlignment = VerticalAlignment.Top;
        iconTile.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(iconTile, 0);
        grid.Children.Add(iconTile);
        var block = Ui.Text(text, 11.8, FontWeights.Normal, _p.TextSecondaryBrush, wrap: true, lineHeight: 17);
        Grid.SetColumn(block, 1);
        grid.Children.Add(block);
        return new Border
        {
            Child = grid,
            Padding = new Thickness(11),
            Background = _p.Alpha(tint, 0.06),
            CornerRadius = new CornerRadius(11),
            Margin = new Thickness(0, 0, 0, 17),
        };
    }

    private FrameworkElement GuideStep(string number, string title, params FrameworkElement[] content)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 17) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var badge = Ui.NumberBadge(number, _p.Accent, _p, 26, 11.5);
        badge.VerticalAlignment = VerticalAlignment.Top;
        badge.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(badge, 0);
        grid.Children.Add(badge);

        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(title, 13.5, FontWeights.SemiBold, _p.TextPrimaryBrush, Ui.DisplayFont, wrap: true, lineHeight: 18));
        foreach (var element in content)
        {
            element.Margin = new Thickness(0, element.Margin.Top + 8, 0, 0);
            stack.Children.Add(element);
        }
        Grid.SetColumn(stack, 1);
        grid.Children.Add(stack);
        return grid;
    }

    private TextBlock GuideText(string text)
    {
        return Ui.Text(text, 11.7, FontWeights.Normal, _p.TextSecondaryBrush, wrap: true, lineHeight: 17);
    }

    private FrameworkElement GuideCode(string code)
    {
        var text = Ui.Mono(code, 11.2, FontWeights.Medium, _p.TextPrimaryBrush);
        text.TextWrapping = TextWrapping.NoWrap;
        var scroll = new ScrollViewer
        {
            Content = text,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(12, 10, 34, 10),
        };

        var copyIcon = Ui.Icon(Icons.Copy, 11, _p.TextSecondaryBrush);
        var copyOverlay = new Border
        {
            Width = 26,
            Height = 26,
            Background = Brushes.Transparent,
            Child = copyIcon,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 5, 5, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        ToolTipService.SetToolTip(copyOverlay, L10n.S("Копировать", "Copy"));
        copyOverlay.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            try
            {
                Clipboard.SetText(code);
            }
            catch
            {
            }
            copyIcon.Text = Icons.Check;
            copyIcon.Foreground = _p.SuccessBrush;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                copyIcon.Text = Icons.Copy;
                copyIcon.Foreground = _p.TextSecondaryBrush;
            };
            timer.Start();
        };

        var grid = new Grid();
        grid.Children.Add(scroll);
        grid.Children.Add(copyOverlay);
        return new Border
        {
            Child = grid,
            Background = _p.FieldBrush,
            BorderBrush = _p.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
        };
    }

    private StackPanel TroubleRow(string title, string text)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        stack.Children.Add(Ui.Mono(title, 11.4, FontWeights.SemiBold, _p.DangerBrush));
        var block = Ui.Text(text, 11.2, FontWeights.Normal, _p.TextSecondaryBrush, wrap: true, lineHeight: 16);
        block.Margin = new Thickness(0, 2, 0, 0);
        stack.Children.Add(block);
        return stack;
    }
}
