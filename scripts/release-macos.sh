#!/bin/bash
set -euo pipefail

identity=${TYPAIR_CODESIGN_IDENTITY--}
if (( $# )); then
    if [[ $# != 2 || $1 != --sign-identity ]]; then
        echo "Usage: $0 [--sign-identity <identity>]" >&2
        exit 2
    fi
    identity=$2
fi
if [[ ! $identity =~ [^[:space:]] ]]; then
    echo 'Signing identity must not be empty.' >&2
    exit 2
fi

unset CDPATH
root=$(cd -P "$(dirname "$0")/.." && pwd -P)
version=$(xmllint --xpath 'normalize-space(/Project/PropertyGroup/Version)' "$root/Directory.Build.props")
if [[ ! $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo 'Expected a numeric major.minor.patch Version in Directory.Build.props.' >&2
    exit 1
fi

artifacts="$root/artifacts"
output="$artifacts/osx-arm64"
release="$output/Typair-Desktop-$version-osx-arm64"
destination="$release/Typair.app"
for path in "$artifacts" "$output" "$release" "$destination"; do
    if [[ -L $path || ( -e $path && ! -d $path ) ]]; then
        echo "Expected a regular directory: $path" >&2
        exit 1
    fi
done

# Keep the last verified app intact if publishing or signing fails.
mkdir -p "$output"
stage=$(mktemp -d "$output/.typair.XXXXXXXX")
trap 'rm -rf "$stage"' EXIT
app="$stage/Typair.app"
macos="$app/Contents/MacOS"
resources="$app/Contents/Resources"
dotnet publish "$root/Typair.Desktop/Typair.Desktop.csproj" -c Release -r osx-arm64 \
    --self-contained true -p:PublishTrimmed=false -p:PublishSingleFile=false -o "$stage/publish"
chmod +x "$stage/publish/Typair.Desktop"
mkdir -p "$macos" "$resources"

# MacOS is a nested-code directory. Keep managed files in Resources (TN2206),
# with relative links so the .NET host still finds them beside the executable.
for item in "$stage/publish"/*; do
    format=$(file -b "$item")
    if [[ $format == Mach-O* ]]; then
        codesign --force --sign "$identity" "$item"
        mv "$item" "$macos/"
        # The runtime resolves the entry DLL's real path before probing native dependencies.
        if [[ $item != */Typair.Desktop ]]; then
            ln -s "../MacOS/${item##*/}" "$resources/"
        fi
    else
        mv "$item" "$resources/"
        ln -s "../Resources/${item##*/}" "$macos/"
    fi
done
cp "$root/Typair/Assets/Icons/app-icon.icns" "$resources/app-icon.icns"
cat > "$app/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleName</key><string>Typair</string>
    <key>CFBundleDisplayName</key><string>Typair</string>
    <key>CFBundleIdentifier</key><string>com.typair.desktop</string>
    <key>CFBundleVersion</key><string>$version</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>CFBundleExecutable</key><string>Typair.Desktop</string>
    <key>CFBundleIconFile</key><string>app-icon.icns</string>
    <key>LSUIElement</key><true/>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSLocalNetworkUsageDescription</key><string>允许局域网内的手机与 Typair 配对并向此 Mac 发送文本。</string>
</dict>
</plist>
EOF
plutil -lint "$app/Contents/Info.plist"

codesign --force --sign "$identity" "$app"
codesign --verify --deep --strict "$app"

mkdir -p "$release"
rm -rf "$destination"
mv "$app" "$destination"
echo "Published $destination"
