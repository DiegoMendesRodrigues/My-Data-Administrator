#!/usr/bin/env bash
# Makes the DEB, RPM, tarball and AppImage from a published linux-x64 copy. The tools are pinned by version and hash.
set -euo pipefail

cd "$(dirname "$0")/../../.."
version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)"
source="artifacts/publish/linux-x64"
output="artifacts/packages"
tools="artifacts/tools"
mkdir -p "$output" "$tools"

fetch() { # url sha256 target
  curl -fsSL -o "$3" "$1"
  echo "$2  $3" | sha256sum -c -
}

fetch https://github.com/goreleaser/nfpm/releases/download/v2.49.2/nfpm_2.49.2_Linux_x86_64.tar.gz \
  494554fc9105c0bcea5c5e8e6cb9b4ac155ff5b22f27501c9e9e8d8803ca1c15 "$tools/nfpm.tar.gz"
fetch https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage \
  ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0 "$tools/appimagetool"
fetch https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64 \
  2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d "$tools/runtime"
tar -xzf "$tools/nfpm.tar.gz" -C "$tools" nfpm
chmod +x "$tools/appimagetool" "$source/MyDataAdministrator" "$source/connector-host/MyDataAdministrator.ConnectorHost"

for packager in deb rpm; do
  VERSION="$version" "$tools/nfpm" package --config eng/packaging/linux/nfpm.yaml --packager "$packager" \
    --target "$output/MyDataAdministrator-$version-linux-x64.$packager"
done

tar -czf "$output/MyDataAdministrator-$version-linux-x64.tar.gz" -C "$source" --transform "s,^\.,MyDataAdministrator-$version," .

appdir="artifacts/AppDir"
rm -rf "$appdir"
mkdir -p "$appdir/usr/bin"
cp -a "$source/." "$appdir/usr/bin/"
cp eng/packaging/linux/mydataadministrator.desktop "$appdir/"
cp src/Presentation/Presentation.Controls/Assets/Logo/logotipo_proposta_4_256x256.png "$appdir/mydataadministrator.png"
ln -s usr/bin/MyDataAdministrator "$appdir/AppRun"
ARCH=x86_64 "$tools/appimagetool" --appimage-extract-and-run --no-appstream --runtime-file "$tools/runtime" \
  "$appdir" "$output/MyDataAdministrator-$version-linux-x64.AppImage"
