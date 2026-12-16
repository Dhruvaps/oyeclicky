#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
dotnet restore OyeClicky.slnx --locked-mode
dotnet run --project Checks -c Release --no-restore
case "$(uname -s)" in
  Linux*) dotnet msbuild Desktop -t:Compile -p:Configuration=Release -p:WindowsAppSDKSelfContained=false
          echo 'Managed compilation only. Windows resource generation requires Windows.' ;;
  *) dotnet build OyeClicky.slnx -c Release --no-restore ;;
esac
