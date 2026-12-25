import SwiftUI
import AppKit
import TunnelCore

private enum SSHGuideTab: String, CaseIterable, Identifiable {
    case mac
    case server
    case check

    var id: String { rawValue }

    var title: String {
        switch self {
        case .mac: return L10n.s("На этом Mac", "On this Mac")
        case .server: return L10n.s("На сервере", "On the server")
        case .check: return L10n.s("Проверка", "Test")
        }
    }

    var icon: String {
        switch self {
        case .mac: return "laptopcomputer"
        case .server: return "server.rack"
        case .check: return "checkmark.seal"
        }
    }
}

struct SSHSetupGuideView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.dismiss) private var dismiss
    @Environment(\.palette) private var p
    @State private var tab: SSHGuideTab = .mac
    @State private var copiedID: String?

    var body: some View {
        VStack(spacing: 0) {
            header
            tabBar
            Divider().overlay(p.border)
            ScrollView {
                Group {
                    switch tab {
                    case .mac: macTab
                    case .server: serverTab
                    case .check: checkTab
                    }
                }
                .padding(.horizontal, 24)
                .padding(.vertical, 20)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            Divider().overlay(p.border)
            footer
        }
        .frame(width: 790, height: 680)
        .background(p.background)
    }

    // MARK: - Chrome

    private var header: some View {
        HStack(alignment: .top, spacing: 13) {
            Image(systemName: "key.horizontal.fill")
                .font(.system(size: 19, weight: .semibold))
                .foregroundStyle(p.accent)
                .frame(width: 42, height: 42)
                .background(p.accent.opacity(0.11), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
            VStack(alignment: .leading, spacing: 4) {
                Text(L10n.s("SSH-доступ по ключу", "SSH access with a key"))
                    .font(.system(size: 22, weight: .bold, design: .rounded))
                    .foregroundStyle(p.textPrimary)
                Text(L10n.s("Пошаговая настройка этого Mac и удалённого сервера. Приложение использует только ключи и не запрашивает пароль SSH.",
                            "Step-by-step setup for this Mac and the remote server. The app uses keys only and never asks for an SSH password."))
                    .font(.system(size: 12.3))
                    .foregroundStyle(p.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 8)
            Button {
                dismiss()
            } label: {
                Image(systemName: "xmark")
                    .font(.system(size: 11, weight: .bold))
                    .frame(width: 26, height: 26)
            }
            .buttonStyle(IconButtonStyle(tint: p.textSecondary))
            .help(L10n.s("Закрыть", "Close"))
        }
        .padding(.horizontal, 24)
        .padding(.top, 20)
        .padding(.bottom, 14)
    }

    private var tabBar: some View {
        HStack(spacing: 6) {
            ForEach(SSHGuideTab.allCases) { item in
                Button {
                    tab = item
                } label: {
                    HStack(spacing: 6) {
                        Image(systemName: item.icon)
                            .font(.system(size: 11, weight: .semibold))
                        Text(item.title)
                            .font(.system(size: 12.2, weight: .semibold))
                    }
                    .foregroundStyle(tab == item ? p.accent : p.textSecondary)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 7)
                    .background(tab == item ? p.accentSoft : Color.clear,
                                in: RoundedRectangle(cornerRadius: 9, style: .continuous))
                }
                .buttonStyle(.plain)
            }
            Spacer()
            Text(L10n.s("Примеры для OpenSSH", "OpenSSH examples"))
                .font(.system(size: 10.4))
                .foregroundStyle(p.textTertiary)
        }
        .padding(.horizontal, 24)
        .padding(.bottom, 12)
    }

    private var footer: some View {
        HStack(spacing: 10) {
            Image(systemName: "lock.shield.fill")
                .font(.system(size: 12, weight: .semibold))
                .foregroundStyle(p.success)
            Text(L10n.s("Приватный ключ и парольная фраза никогда не покидают этот Mac. На сервер отправляется только файл .pub.",
                        "The private key and its passphrase never leave this Mac. Only the .pub file goes to the server."))
                .font(.system(size: 10.8))
                .foregroundStyle(p.textSecondary)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 8)
            Button {
                dismiss()
            } label: {
                Text(L10n.s("Готово", "Done"))
            }
            .buttonStyle(PrimaryButtonStyle())
        }
        .padding(.horizontal, 24)
        .padding(.vertical, 14)
    }

    // MARK: - Mac tab

    private var macTab: some View {
        VStack(alignment: .leading, spacing: 17) {
            guideNote(icon: "lightbulb.fill",
                      text: L10n.s("Уже есть ключ? Используйте его имя вместо id_ed25519 (например, id_rsa). Если ключ создан с парольной фразой, его нужно добавить в ssh-agent — иначе приложение не сможет запросить пароль.",
                                   "Already have a key? Use its name instead of id_ed25519 (for example, id_rsa). If the key has a passphrase, add it to ssh-agent first — the app cannot prompt for it."),
                      tint: p.accent)

            guideStep("1", L10n.s("Создайте ключ, если его ещё нет", "Create a key if you do not have one")) {
                guideCode("mac-keygen", "ssh-keygen -t ed25519 -C \"you@example.com\"")
                guideText(L10n.s("Нажмите Return, чтобы сохранить ключ в ~/.ssh/id_ed25519. Парольную фразу можно задать здесь же. Публичный ключ — это файл .pub; именно его передают на сервер. Приватный ключ без .pub никому не отправляйте.",
                                 "Press Return to save the key to ~/.ssh/id_ed25519. You can set a passphrase here. The .pub file is the public key — that is what you copy to the server. Never share the private key without .pub."))
            }

            guideStep("2", L10n.s("Добавьте ключ в ssh-agent", "Add the key to ssh-agent")) {
                guideCode("mac-agent", "ssh-add --apple-use-keychain ~/.ssh/id_ed25519")
                guideText(L10n.s("На macOS парольная фраза сохранится в связке ключей, и SSHeer сможет пользоваться ключом без запроса. Если ваша версия ssh-add не знает --apple-use-keychain, выполните: ssh-add ~/.ssh/id_ed25519.",
                                 "On macOS the passphrase is stored in Keychain, so SSHeer can use the key without prompting. If your ssh-add does not support --apple-use-keychain, run: ssh-add ~/.ssh/id_ed25519."))
            }

            guideStep("3", L10n.s("Скопируйте публичный ключ", "Copy the public key")) {
                guideCode("mac-copy", "pbcopy < ~/.ssh/id_ed25519.pub")
                guideText(L10n.s("В буфере обмена окажется одна строка вида ssh-ed25519 AAAA… you@example.com. Это публичная часть ключа; вставлять её в личные сообщения не нужно, но на свой сервер — можно.",
                                 "The clipboard now contains one line like ssh-ed25519 AAAA… you@example.com. This is the public half of the key; there is no need to post it publicly, but it is safe to paste it into your own server."))
            }

            guideStep("4", L10n.s("Проверьте права и выберите ключ в приложении", "Check permissions and choose the key in the app")) {
                guideCode("mac-perms", "chmod 700 ~/.ssh\nchmod 600 ~/.ssh/id_ed25519\nchmod 644 ~/.ssh/id_ed25519.pub")
                guideText(L10n.s("В разделе «Подключение» нажмите «Выбрать…» и укажите приватный ключ. Или оставьте поле пустым: приложение подхватит ключ из ssh-agent и стандартные ключи из ~/.ssh.",
                                 "In Connection press “Choose…” and select the private key. Or leave the field empty: the app will use ssh-agent and the default keys in ~/.ssh."))
            }
        }
    }

    // MARK: - Server tab

    private var serverTab: some View {
        VStack(alignment: .leading, spacing: 17) {
            guideNote(icon: "terminal.fill",
                      text: L10n.s("Выполняйте команды на сервере под своим обычным логином; sudo используйте только там, где он указан. Настройки sshd применяются к системе, поэтому сохраните текущую сессию открытой, пока не проверите новый вход.",
                                   "Run the commands on the server as your normal login; use sudo only where shown. sshd changes affect the whole system, so keep your current session open until the new login is verified."),
                      tint: p.accent)

            guideStep("1", L10n.s("Установите и запустите OpenSSH-сервер", "Install and start the OpenSSH server")) {
                guideCode("srv-install",
                          "# Debian / Ubuntu\nsudo apt update && sudo apt install -y openssh-server\nsudo systemctl enable --now ssh\n\n# Fedora / RHEL\nsudo dnf install -y openssh-server\nsudo systemctl enable --now sshd")
                guideText(L10n.s("На macOS включите «Системные настройки» → «Общий доступ» → «Удалённый вход». На других системах убедитесь, что sshd запущен и слушает нужный порт.",
                                 "On macOS enable System Settings → General → Sharing → Remote Login. On other systems make sure sshd is running and listening on the required port."))
            }

            guideStep("2", L10n.s("Подготовьте каталог ключей", "Prepare the key directory")) {
                guideCode("srv-dir", "mkdir -p ~/.ssh\nchmod 700 ~/.ssh\ntouch ~/.ssh/authorized_keys\nchmod 600 ~/.ssh/authorized_keys")
                guideText(L10n.s("Эти команды выполняются от имени пользователя, под которым вы будете входить. Файл authorized_keys должен принадлежать этому пользователю.",
                                 "Run these commands as the user you will log in as. The authorized_keys file must be owned by that user."))
            }

            guideStep("3", L10n.s("Добавьте публичный ключ", "Add the public key")) {
                guideCode("srv-key", "echo 'ssh-ed25519 AAAA... you@example.com' >> ~/.ssh/authorized_keys")
                guideText(L10n.s("Замените строку в кавычках на одну строку из файла ~/.ssh/id_ed25519.pub с вашего Mac. Можно также вставить её вручную в редакторе. Не добавляйте приватный ключ и не меняйте строку ключа.",
                                 "Replace the quoted value with the single line from ~/.ssh/id_ed25519.pub on your Mac. You can paste it manually in an editor too. Do not add the private key or alter the key line."))
            }

            guideStep("4", L10n.s("Проверьте настройки sshd", "Check the sshd settings")) {
                guideCode("srv-sshd",
                          "PubkeyAuthentication yes\nAuthorizedKeysFile .ssh/authorized_keys\nPasswordAuthentication no\nPermitRootLogin no")
                guideText(L10n.s("Эти строки должны быть в /etc/ssh/sshd_config. На Ubuntu также проверьте файлы в /etc/ssh/sshd_config.d/ — они могут переопределять значения. Отключайте PasswordAuthentication только после того, как вход по ключу уже работает, и не закрывайте текущую сессию.",
                                 "These lines belong in /etc/ssh/sshd_config. On Ubuntu also check files in /etc/ssh/sshd_config.d/ — they can override values. Disable PasswordAuthentication only after key login is already working, and do not close your current session."))
                guideCode("srv-reload",
                          "sudo sshd -t\nsudo systemctl reload ssh    # Debian / Ubuntu\nsudo systemctl reload sshd   # Fedora / RHEL")
            }

            guideStep("5", L10n.s("Откройте SSH-порт и проверьте права", "Open the SSH port and check permissions")) {
                guideCode("srv-firewall", "sudo ufw allow OpenSSH\n# или откройте TCP 22 в группе безопасности облака")
                guideText(L10n.s("Домашний каталог не должен быть доступен на запись группе и остальным: chmod 755 ~. Если используется SELinux (Fedora / RHEL), выполните restorecon -Rv ~/.ssh.",
                                 "The home directory must not be writable by group or others: chmod 755 ~. On SELinux systems (Fedora / RHEL), run restorecon -Rv ~/.ssh."))
            }
        }
    }

    // MARK: - Check tab

    private var checkTab: some View {
        VStack(alignment: .leading, spacing: 17) {
            guideStep("1", L10n.s("Проверьте вход с этого Mac", "Test login from this Mac")) {
                guideCode("check-login", "ssh -p 22 -i ~/.ssh/id_ed25519 -o IdentitiesOnly=yes user@SERVER_IP")
                guideText(L10n.s("Пароль не должен запрашиваться. При первом входе подтвердите отпечаток ключа хоста. Приложение использует тот же ключ и тот же known_hosts.",
                                 "It must not ask for a password. On first login, confirm the host key fingerprint. The app uses the same key and the same known_hosts."))
            }

            guideStep("2", L10n.s("Проверьте, что ключ виден агенту", "Check that the agent sees the key")) {
                guideCode("check-agent", "ssh-add -l")
                guideText(L10n.s("В списке должна быть строка с вашим ключом. Если агент пуст, вернитесь на вкладку «На этом Mac» и выполните ssh-add.",
                                 "The list should include a line for your key. If the agent is empty, go back to “On this Mac” and run ssh-add."))
            }

            guideStep("3", L10n.s("Проверьте SOCKS5-тоннель вручную", "Test the SOCKS5 tunnel manually")) {
                guideCode("check-tunnel",
                          "ssh -N -D 127.0.0.1:1080 -p 22 -i ~/.ssh/id_ed25519 \\\n  -o IdentitiesOnly=yes user@SERVER_IP")
                guideText(L10n.s("В другом окне Терминала запросите сайт через локальный SOCKS5:",
                                 "In another Terminal window, request a site through the local SOCKS5 proxy:"))
                guideCode("check-curl", "curl --socks5-hostname 127.0.0.1:1080 https://example.com/")
                guideText(L10n.s("Если получен ответ, нажмите Control-C в первом окне, вернитесь в приложение и нажмите «Подключить». Если нет — посмотрите раздел ниже.",
                                 "If you get a response, press Control-C in the first window, return to the app and press Connect. If not, see the troubleshooting below."))
            }

            VStack(alignment: .leading, spacing: 10) {
                SectionLabel(text: "Если не получается", icon: "wrench.and.screwdriver.fill")
                troubleRow(L10n.s("Permission denied (publickey)", "Permission denied (publickey)"),
                           L10n.s("Проверьте логин, путь к ключу и строку в authorized_keys. Убедитесь, что в sshd включён PubkeyAuthentication и что вы не указываете чужой ключ.",
                                  "Check the login, key path and the line in authorized_keys. Make sure PubkeyAuthentication is enabled in sshd and that you are using the right key."))
                troubleRow("UNPROTECTED PRIVATE KEY FILE",
                           L10n.s("Выполните chmod 600 ~/.ssh/id_ed25519. Приложение тоже проверяет права и не запустит ssh с открытым ключом.",
                                  "Run chmod 600 ~/.ssh/id_ed25519. The app also checks permissions and will not start ssh with an exposed key."))
                troubleRow("Host key verification failed",
                           L10n.s("Ключ хоста изменился. Не отключайте проверку вслепую: проверьте отпечаток сервера через доверенный канал, затем удалите устаревшую строку командой ssh-keygen -R.",
                                  "The host key changed. Do not disable verification blindly: confirm the server fingerprint through a trusted channel, then remove the stale entry with ssh-keygen -R."))
                troubleRow(L10n.s("Connection timed out / refused", "Connection timed out / refused"),
                           L10n.s("Проверьте адрес, порт, запущен ли sshd, а также firewall или группу безопасности облака.",
                                  "Check the address and port, whether sshd is running, and the firewall or cloud security group."))
            }
            .padding(14)
            .background(p.card, in: RoundedRectangle(cornerRadius: 13, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 13, style: .continuous).strokeBorder(p.border, lineWidth: 1))
        }
    }

    // MARK: - Building blocks

    private func guideNote(icon: String, text: String, tint: Color) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Image(systemName: icon)
                .font(.system(size: 12, weight: .semibold))
                .foregroundStyle(tint)
                .frame(width: 24, height: 24)
                .background(tint.opacity(0.11), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
            Text(text)
                .font(.system(size: 11.8))
                .foregroundStyle(p.textSecondary)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)
        }
        .padding(11)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(tint.opacity(0.06), in: RoundedRectangle(cornerRadius: 11, style: .continuous))
    }

    private func guideStep<Content: View>(_ number: String, _ title: String,
                                         @ViewBuilder content: () -> Content) -> some View {
        HStack(alignment: .top, spacing: 12) {
            Text(number)
                .font(.system(size: 11.5, weight: .bold, design: .rounded))
                .foregroundStyle(p.accent)
                .frame(width: 26, height: 26)
                .background(p.accent.opacity(0.11), in: Circle())
            VStack(alignment: .leading, spacing: 8) {
                Text(title)
                    .font(.system(size: 13.5, weight: .semibold, design: .rounded))
                    .foregroundStyle(p.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                content()
            }
        }
    }

    private func guideText(_ text: String) -> some View {
        Text(text)
            .font(.system(size: 11.7))
            .foregroundStyle(p.textSecondary)
            .lineSpacing(2)
            .fixedSize(horizontal: false, vertical: true)
    }

    private func guideCode(_ id: String, _ code: String) -> some View {
        GuideCodeBlock(id: id, code: code, copiedID: $copiedID)
    }

    private func troubleRow(_ title: String, _ text: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title)
                .font(.system(size: 11.4, weight: .semibold, design: .monospaced))
                .foregroundStyle(p.danger)
            Text(text)
                .font(.system(size: 11.2))
                .foregroundStyle(p.textSecondary)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

private struct GuideCodeBlock: View {
    @Environment(\.palette) private var p
    let id: String
    let code: String
    @Binding var copiedID: String?

    private var copied: Bool { copiedID == id }

    var body: some View {
        ZStack(alignment: .topTrailing) {
            ScrollView(.horizontal, showsIndicators: false) {
                Text(code)
                    .font(.system(size: 11.2, weight: .medium, design: .monospaced))
                    .foregroundStyle(p.textPrimary)
                    .textSelection(.enabled)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 10)
                    .padding(.trailing, 34)
                    .fixedSize(horizontal: true, vertical: true)
            }

            Button {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(code, forType: .string)
                copiedID = id
            } label: {
                Image(systemName: copied ? "checkmark" : "doc.on.doc")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundStyle(copied ? p.success : p.textSecondary)
                    .frame(width: 26, height: 26)
            }
            .buttonStyle(.plain)
            .padding(5)
            .help(copied ? L10n.s("Скопировано", "Copied") : L10n.s("Копировать", "Copy"))
        }
        .background(p.field, in: RoundedRectangle(cornerRadius: 9, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 9, style: .continuous).strokeBorder(p.border, lineWidth: 1))
    }
}
