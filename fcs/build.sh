#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."
export BUILDING_USING_DOTNET=true
export FSharpNetCoreProductTargetFramework=net10.0
for project in buildtools/fslex buildtools/fsyacc src/FSharp.Build; do
    dotnet build -c Release "$project"
done
dotnet build -c Release -p:CopyLocalLockFileAssemblies=true src/Compiler
dotnet run -c Release --project fcs/fcs-test/fcs-test.fsproj
echo "Binaries: artifacts/bin/FSharp.Compiler.Service/Release/net10.0/"
