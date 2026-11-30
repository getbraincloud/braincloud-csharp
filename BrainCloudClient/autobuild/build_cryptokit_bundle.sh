#!/bin/bash
# Builds Assets/Plugins/macOS/BrainCloudDirectCrypto.bundle (arm64 and x86_64) from
# Assets/Plugins/iOS/BrainCloudDirectCrypto.swift, for direct connect encryption on macOS players.
# Run it on a Mac with Xcode after changing the Swift file, then commit the bundle.
# It is signed ad hoc only: games sign it with their own identity when they sign their app.
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
PLUGINS="$HERE/../Assets/Plugins"
SOURCE="$PLUGINS/iOS/BrainCloudDirectCrypto.swift"
BUNDLE="$PLUGINS/macOS/BrainCloudDirectCrypto.bundle"
NAME=BrainCloudDirectCrypto

# The Command Line Tools lack the x86_64 Swift compatibility libraries
if [[ -z "${DEVELOPER_DIR:-}" && "$(xcode-select -p)" == *CommandLineTools* && -d /Applications/Xcode.app ]]; then
  export DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer
fi

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

# CryptoKit needs macOS 10.15; on older systems the bundle loads (or fails to) and reports no cipher
for TARGET in arm64-apple-macos11.0 x86_64-apple-macos10.13; do
  xcrun --sdk macosx swiftc -O -parse-as-library -module-name "$NAME" -target "$TARGET" \
    -emit-executable -Xlinker -bundle "$SOURCE" -o "$WORK/$TARGET"
done

rm -rf "$BUNDLE"
mkdir -p "$BUNDLE/Contents/MacOS"
xcrun lipo -create "$WORK"/arm64-apple-macos11.0 "$WORK"/x86_64-apple-macos10.13 -output "$BUNDLE/Contents/MacOS/$NAME"
xcrun strip -x "$BUNDLE/Contents/MacOS/$NAME"

cat > "$BUNDLE/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>CFBundleDevelopmentRegion</key>
	<string>en</string>
	<key>CFBundleExecutable</key>
	<string>$NAME</string>
	<key>CFBundleIdentifier</key>
	<string>com.bitheads.braincloud.directcrypto</string>
	<key>CFBundleInfoDictionaryVersion</key>
	<string>6.0</string>
	<key>CFBundleName</key>
	<string>$NAME</string>
	<key>CFBundlePackageType</key>
	<string>BNDL</string>
	<key>CFBundleShortVersionString</key>
	<string>1.0</string>
	<key>CFBundleVersion</key>
	<string>1</string>
	<key>CFBundleSupportedPlatforms</key>
	<array>
		<string>MacOSX</string>
	</array>
	<key>LSMinimumSystemVersion</key>
	<string>10.13</string>
</dict>
</plist>
EOF

# After Info.plist, which the signature covers
codesign --force --sign - "$BUNDLE"
xcrun lipo -info "$BUNDLE/Contents/MacOS/$NAME"
echo "Built $BUNDLE"
