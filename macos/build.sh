#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WORK="$ROOT/dist/macos-build"
APP="$ROOT/dist/Screen to OMT.app"
mkdir -p "$WORK/deps" "$APP/Contents/MacOS" "$APP/Contents/Frameworks" "$APP/Contents/Resources/Runtime" "$APP/Contents/Resources/Licenses"
fetch() {
  local url="$1" file="$2" hash="$3"
  if [[ ! -f "$file" ]]; then curl --fail --location --retry 3 --output "$file" "$url"; fi
  echo "$hash  $file" | shasum -a 256 -c -
}
for arch in arm64 x86_64; do
  upstream="$arch"; [[ "$arch" != arm64 ]] || upstream=aarch64
  name="scrcpy-macos-$upstream-v5.0.1"
  hash=31a5467a9e907f162b093267cbbab1276b15c6e709c2ea8159566a8d165beb50
  [[ "$arch" != arm64 ]] || hash=33611e51977a8289e2e124b220f727895181ef2eb9060e0987a4dc2db9cf0d6b
  fetch "https://github.com/Genymobile/scrcpy/releases/download/v5.0.1/$name.tar.gz" "$WORK/deps/$name.tar.gz" "$hash"
  tar -xzf "$WORK/deps/$name.tar.gz" -C "$WORK/deps"
  mkdir -p "$APP/Contents/Resources/Runtime/$arch"
  cp -R "$WORK/deps/$name/." "$APP/Contents/Resources/Runtime/$arch/"
  chmod +x "$APP/Contents/Resources/Runtime/$arch/adb" "$APP/Contents/Resources/Runtime/$arch/scrcpy"
done
omt=OpenMediaTransport.Binaries.Release.v1.0.0.19.zip
fetch "https://github.com/openmediatransport/libomtnet/releases/download/v1.0.0.19/$omt" "$WORK/deps/$omt" c62460174499dabe703e3e57372daf5f1dd95f890355d11e30052b9ed35bdac4
mkdir -p "$WORK/deps/omt"
unzip -oq "$WORK/deps/$omt" 'Libraries/MacOS/*' LICENSE.txt -d "$WORK/deps/omt"
cp "$WORK/deps/omt/LICENSE.txt" "$APP/Contents/Resources/Licenses/OMT.txt"
cp "$WORK/deps/omt/Libraries/MacOS/"*.dylib "$APP/Contents/Frameworks/"
cp "$ROOT/THIRD_PARTY.md" "$APP/Contents/Resources/Licenses/THIRD_PARTY.md"
for library in "$APP/Contents/Frameworks/"*.dylib; do
  lipo "$library" -verify_arch arm64 x86_64
  install_name_tool -id "@rpath/$(basename "$library")" "$library"
  while read -r dependency; do
    base="$(basename "$dependency")"
    if [[ -f "$APP/Contents/Frameworks/$base" ]]; then install_name_tool -change "$dependency" "@loader_path/$base" "$library"; fi
  done < <(otool -L "$library" | tail -n +2 | awk '{print $1}')
done
SDK="$(xcrun --sdk macosx --show-sdk-path)"
for arch in arm64 x86_64; do
  clang++ -std=c++17 -O2 -arch "$arch" -mmacosx-version-min=13.0 -isysroot "$SDK" -I "$WORK/deps/omt/Libraries/MacOS" -c "$ROOT/macos/Sources/OMTBridge.cpp" -o "$WORK/bridge-$arch.o"
  swiftc -swift-version 5 -O -target "$arch-apple-macos13.0" -sdk "$SDK" -import-objc-header "$ROOT/macos/Sources/OMTBridge.h" \
    "$ROOT/macos/Sources/"*.swift "$WORK/bridge-$arch.o" -L "$APP/Contents/Frameworks" -lomt -lvmx -lc++ \
    -framework AVFoundation -framework AppKit -framework SwiftUI -framework ScreenCaptureKit -framework CoreMedia -framework CoreVideo -framework CoreImage \
    -Xlinker -rpath -Xlinker @executable_path/../Frameworks -o "$WORK/ScreenToOMT-$arch"
done
lipo -create "$WORK/ScreenToOMT-arm64" "$WORK/ScreenToOMT-x86_64" -output "$APP/Contents/MacOS/ScreenToOMT"
lipo "$APP/Contents/MacOS/ScreenToOMT" -verify_arch arm64 x86_64
cp "$ROOT/macos/Info.plist" "$APP/Contents/Info.plist"
ICONSET="$WORK/ScreenToOMT.iconset"
mkdir -p "$ICONSET"
for size in 16 32 128 256 512; do
  sips -z "$size" "$size" "$ROOT/assets/screen-to-omt-gray-green-v1.png" --out "$ICONSET/icon_${size}x${size}.png" >/dev/null
  double=$((size*2))
  sips -z "$double" "$double" "$ROOT/assets/screen-to-omt-gray-green-v1.png" --out "$ICONSET/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/ScreenToOMT.icns"
python3 "$ROOT/macos/verify_bundle.py" "$APP"
for item in "$APP/Contents/Frameworks/"*.dylib "$APP/Contents/Resources/Runtime/"*/adb "$APP/Contents/Resources/Runtime/"*/scrcpy; do
  codesign --force --sign - --timestamp=none "$item"
done
codesign --force --sign - --timestamp=none "$APP"
codesign --verify --deep --strict "$APP"
"$APP/Contents/MacOS/ScreenToOMT" --self-test
ditto -c -k --sequesterRsrc --keepParent "$APP" "$ROOT/dist/Screen-to-OMT-macOS-universal-test.zip"
echo "Built universal Screen to OMT app (ad-hoc signed; not notarized)."
