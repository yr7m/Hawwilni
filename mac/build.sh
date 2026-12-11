#!/bin/bash
# Builds حوّلني.app, copies it to Applications and opens it.
# Needs Apple's free command line tools once: xcode-select --install
set -e
cd "$(dirname "$0")"
NAME="حوّلني.app"
APP="build/$NAME"
rm -rf build
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

swiftc -O main.swift -o "$APP/Contents/MacOS/Hawwilni"
cp ArefRuqaa-Regular.ttf "$APP/Contents/Resources/Ruqaa.ttf"

ICONSET=build/AppIcon.iconset
mkdir -p "$ICONSET"
for s in 16 32 128 256 512; do
  sips -z $s $s icon.png --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) icon.png --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"

cat > "$APP/Contents/Info.plist" <<'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleExecutable</key><string>Hawwilni</string>
  <key>CFBundleIdentifier</key><string>local.awbd.hawwilni</string>
  <key>CFBundleName</key><string>حوّلني</string>
  <key>CFBundleDisplayName</key><string>حوّلني</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
EOF

codesign --force --deep -s - "$APP"   # local signature, so macOS remembers the permissions

DEST=/Applications
[ -w "$DEST" ] || { DEST="$HOME/Applications"; mkdir -p "$DEST"; }
pkill -x Hawwilni || true
rm -rf "$DEST/$NAME"
cp -R "$APP" "$DEST/"
ln -sfn "$DEST/$NAME" "$HOME/Desktop/$NAME"   # Desktop shortcut
open "$DEST/$NAME"
echo "تم: $DEST/$NAME"