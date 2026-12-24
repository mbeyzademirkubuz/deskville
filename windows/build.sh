#!/bin/bash
# "dist/Deskville Windows.zip" üretir. Mac'te de derlenir; çalıştırmak için Windows gerekir.
set -euo pipefail
cd "$(dirname "$0")"

dotnet test OfficeCore.Tests
folder="../dist/windows/Deskville"
zip="../dist/Deskville Windows.zip"
rm -rf "$folder" "$zip"
dotnet publish Deskville -c Release -o "$folder"
(cd ../dist/windows && zip -qr "../Deskville Windows.zip" "Deskville")
echo "Hazır: dist/Deskville Windows.zip"
