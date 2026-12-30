#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
swiftc Sources/Core.swift Sources/Translation.swift Sources/Update.swift Sources/Package.swift Tests/main.swift -o build/check
build/check "$@"
