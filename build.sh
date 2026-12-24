#!/bin/bash
# "dist/Deskville.app" üretir.
set -euo pipefail
cd "$(dirname "$0")"

swift build -c release --product AgentsOffice
binary="$(swift build -c release --show-bin-path)/AgentsOffice"

app="dist/Deskville.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$binary" "$app/Contents/MacOS/AgentsOffice"
cp -R Web "$app/Contents/Resources/Web"
[ -f Assets/AppIcon.icns ] && cp Assets/AppIcon.icns "$app/Contents/Resources/"
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Deskville</string>
  <key>CFBundleDisplayName</key><string>Deskville</string>
  <key>CFBundleIdentifier</key><string>local.agents-office</string>
  <key>CFBundleExecutable</key><string>AgentsOffice</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST
codesign --force --sign - "$app" 2>/dev/null
echo "Hazır: $app"
