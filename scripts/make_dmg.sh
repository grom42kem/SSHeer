#!/bin/zsh
# Build the styled SSHeer disk image (drag-to-Applications layout).
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

APP_NAME="SSHeer"
VERSION="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' Resources/Info.plist)"
VOLUME_NAME="$APP_NAME $VERSION"
BACKGROUND_DIR="$ROOT/Resources/dmg"
RELEASE_DIR="$ROOT/release/$APP_NAME-$VERSION"
DMG_PATH="$RELEASE_DIR/$APP_NAME-$VERSION.dmg"
WORK_DIR="$(mktemp -d "${TMPDIR:-/tmp}/ssheer-dmg.XXXXXX")"
VOLUME_PATH="$WORK_DIR/volume"
MOUNT_POINT="/Volumes/$VOLUME_NAME"
RW_IMAGE="$WORK_DIR/rw.dmg"
APP_PATH="$ROOT/build/$APP_NAME.app"

cleanup() {
  hdiutil detach "$MOUNT_POINT" >/dev/null 2>&1 || true
  rmdir "$MOUNT_POINT" >/dev/null 2>&1 || true
  rm -rf "$WORK_DIR"
}
trap cleanup EXIT

if [[ ! -d "$APP_PATH" ]]; then
  "$ROOT/scripts/build_app.sh"
fi

if [[ ! -f "$BACKGROUND_DIR/background.png" || ! -f "$BACKGROUND_DIR/background@2x.png" ]]; then
  PYTHON="${SSHEER_PYTHON:-python3}"
  if ! "$PYTHON" -c 'import PIL, numpy' >/dev/null 2>&1; then
    echo "Need Pillow and numpy to generate the DMG background. Set SSHEER_PYTHON." >&2
    exit 1
  fi
  "$PYTHON" "$ROOT/scripts/make_dmg_background.py" "$BACKGROUND_DIR"
fi

mkdir -p "$RELEASE_DIR" "$VOLUME_PATH/.background"
ditto "$APP_PATH" "$VOLUME_PATH/$APP_NAME.app"
ln -s /Applications "$VOLUME_PATH/Applications"
cp "$BACKGROUND_DIR/background.png" "$BACKGROUND_DIR/background@2x.png" "$VOLUME_PATH/.background/"
cp "$ROOT/Resources/AppIcon.icns" "$VOLUME_PATH/.VolumeIcon.icns"
SetFile -a C "$VOLUME_PATH" >/dev/null 2>&1 || true
chflags hidden "$VOLUME_PATH/.background" 2>/dev/null || true

rm -f "$RW_IMAGE" "$DMG_PATH"
hdiutil create -volname "$VOLUME_NAME" -srcfolder "$VOLUME_PATH" -fs HFS+ \
  -format UDRW -ov "$RW_IMAGE" >/dev/null
hdiutil attach -nobrowse -readwrite -noverify -noautoopen "$RW_IMAGE" >/dev/null

# hdiutil can drop the custom volume-icon file when the source folder has
# already been assigned a Finder icon flag. Restore it on the writable image.
if [[ ! -f "$MOUNT_POINT/.VolumeIcon.icns" ]]; then
  cp "$ROOT/Resources/AppIcon.icns" "$MOUNT_POINT/.VolumeIcon.icns"
  SetFile -a C "$MOUNT_POINT" >/dev/null 2>&1 || true
fi

# Give Finder a moment to see the freshly mounted volume, then set the
# background, icon size, window frame and icon positions. Finder writes
# the resulting layout to .DS_Store inside the image.
osascript <<APPLESCRIPT
with timeout of 120 seconds
  tell application "Finder"
    tell disk "$VOLUME_NAME"
      open
      set theWindow to container window
      set current view of theWindow to icon view
      set toolbar visible of theWindow to false
      set statusbar visible of theWindow to false
      -- 660 x 420 content plus room for the Finder title bar.
      set the bounds of theWindow to {200, 120, 860, 562}
      set theOptions to the icon view options of theWindow
      set arrangement of theOptions to not arranged
      set icon size of theOptions to 128
      set text size of theOptions to 13
      set label position of theOptions to bottom
      set background picture of theOptions to file ".background:background.png"
      -- Finder positions icon rows by centre in content coordinates.
      set position of item "$APP_NAME.app" of theWindow to {174, 223}
      set position of item "Applications" of theWindow to {486, 223}
      try
        set position of item ".background" of theWindow to {980, 760}
      end try
      close
      open
      update without registering applications
      delay 2
      close
    end tell
  end tell
end timeout
APPLESCRIPT

# Hide build-only items even with "Show all files" enabled, and clean up
# mount scaffolding Finder may have created.
chflags hidden "$MOUNT_POINT/.background" 2>/dev/null || true
rm -rf "$MOUNT_POINT/.fseventsd" "$MOUNT_POINT/.Trashes" "$MOUNT_POINT/.Spotlight-V100"
# Finder may consume the source icon file while applying the window layout;
# put the custom volume icon back before sealing the image.
if [[ ! -f "$MOUNT_POINT/.VolumeIcon.icns" ]]; then
  cp "$ROOT/Resources/AppIcon.icns" "$MOUNT_POINT/.VolumeIcon.icns"
  SetFile -a C "$MOUNT_POINT" >/dev/null 2>&1 || true
fi
sync
hdiutil detach "$MOUNT_POINT" >/dev/null
rmdir "$MOUNT_POINT" 2>/dev/null || true

hdiutil convert "$RW_IMAGE" -format UDZO -imagekey zlib-level=9 -ov -o "$DMG_PATH" >/dev/null 2>&1 || {
  # convert is run before cleanup normally; this fallback only keeps errors clear
  echo "hdiutil convert failed" >&2
  exit 1
}
hdiutil verify "$DMG_PATH" >/dev/null
trap - EXIT
rm -rf "$WORK_DIR"
echo "Built $DMG_PATH"
