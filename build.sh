#!/usr/bin/env bash
set -euo pipefail

sdk=dotnet
if ! command -v "$sdk" > /dev/null && [ -x "$HOME/nuclear_option_mod/.dotnet/dotnet" ]; then
    sdk="$HOME/nuclear_option_mod/.dotnet/dotnet"
fi
exec "$sdk" build -c Release "$@"
