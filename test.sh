#!/bin/bash
# Komut satırı araçları test eklentisini her zaman kendiliğinden bulamıyor; yolu açıkça verilir.
cd "$(dirname "$0")"
exec swift test -Xswiftc -plugin-path -Xswiftc "$(xcode-select -p)/usr/lib/swift/host/plugins/testing" "$@"
