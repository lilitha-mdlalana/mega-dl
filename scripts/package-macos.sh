#!/usr/bin/env bash
# Builds MegaDl.app (self-contained, no .NET install needed) and zips it.
#
#   scripts/package-macos.sh [osx-arm64|osx-x64] [version]
#
# Output: publish/<rid>/MegaDl.app and MegaDl-<rid>.zip in the repo root.
# Must run on macOS: it needs codesign (Apple Silicon refuses to run unsigned
# code, so the bundle gets an ad-hoc signature) and ditto.
set -euo pipefail

RID="${1:-osx-arm64}"
VERSION="${2:-0.1.0}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/publish/$RID"
APP="$OUT/MegaDl.app"

rm -rf "$OUT"
dotnet publish "$ROOT/src/MegaDl.Desktop" -c Release -r "$RID" --self-contained \
  -p:UseAppHost=true -p:Version="$VERSION" -o "$OUT/bin"

mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$OUT/bin/." "$APP/Contents/MacOS/"
rm -f "$APP/Contents/MacOS/"*.pdb
cp "$ROOT/packaging/macos/AppIcon.icns" "$APP/Contents/Resources/"
sed "s/__VERSION__/$VERSION/g" "$ROOT/packaging/macos/Info.plist" > "$APP/Contents/Info.plist"
rm -rf "$OUT/bin"

codesign --force --deep --sign - "$APP"

rm -f "$ROOT/MegaDl-$RID.zip"
ditto -c -k --keepParent "$APP" "$ROOT/MegaDl-$RID.zip"
echo "Built $APP"
echo "Zipped $ROOT/MegaDl-$RID.zip"
