#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p build
swiftc -target "$(uname -m)-apple-macos13.0" Sources/{Core,Engine,Extras,Input,PageDrag,Translation,TranslationUI}.swift Tests/Listener/main.swift -o build/listener-check
build/listener-check
