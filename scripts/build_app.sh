#!/bin/zsh
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

APP_NAME="SSHeer"
APP="$ROOT/build/$APP_NAME.app"

if [[ "$APP" != "$ROOT/build/"* ]]; then
  echo "Refusing to replace unexpected app path: $APP" >&2
  exit 1
fi

swift build -c release --product SSHeer
BIN_DIR="$(swift build -c release --show-bin-path)"

if [[ ! -f "Resources/AppIcon.icns" ]]; then
  echo "Generating app icon…"
  PYTHON="${SSHEER_PYTHON:-python3}"
  if ! "$PYTHON" -c 'import PIL, numpy' >/dev/null 2>&1; then
    echo "Pillow and numpy are required once to generate the icon." >&2
    echo "Set SSHTUNNEL_PYTHON to a Python with Pillow installed, or run scripts/make_icon.py manually." >&2
    exit 1
  fi
  rm -rf "$ROOT/Resources/AppIcon.iconset"
  "$PYTHON" scripts/make_icon.py "$ROOT/Resources/AppIcon.iconset"
  iconutil -c icns "$ROOT/Resources/AppIcon.iconset" -o "$ROOT/Resources/AppIcon.icns"
fi

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN_DIR/SSHeer" "$APP/Contents/MacOS/SSHeer"
cp "$ROOT/Resources/Info.plist" "$APP/Contents/Info.plist"
cp "$ROOT/Resources/AppIcon.icns" "$APP/Contents/Resources/AppIcon.icns"
mkdir -p "$APP/Contents/Resources/en.lproj" "$APP/Contents/Resources/ru.lproj"
cp "$ROOT/Resources/en.lproj/Localizable.strings" "$APP/Contents/Resources/en.lproj/Localizable.strings"
cp "$ROOT/Resources/ru.lproj/Localizable.strings" "$APP/Contents/Resources/ru.lproj/Localizable.strings"
printf 'APPL????' > "$APP/Contents/PkgInfo"

# Ad-hoc signing is enough for a locally built app. No sandbox or special
# entitlements are used: the app invokes /usr/bin/ssh and /usr/sbin/networksetup.
codesign --force --deep --sign - --identifier ru.grom.SSHeer "$APP" >/dev/null
codesign --verify --deep --strict "$APP"
echo "Built $APP"
