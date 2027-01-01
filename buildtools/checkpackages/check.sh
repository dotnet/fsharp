#!/usr/bin/env bash
set -uo pipefail

if [ $# -ne 1 ]; then
    echo "Usage: $0 <project|analyzers>" >&2
    exit 1
fi

project="$1"

if [[ "$project" == analyzers ]]; then
    scriptroot="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
    version=$(dotnet msbuild "$scriptroot/../../eng/Versions.props" -nologo -getProperty:AnalyzerContractsVersionPrefix) || exit $?
    for name in contracts authoring cli bannedapi publicapi; do
        id="fsharp.analyzers.$name"
        uri="https://api.nuget.org/v3-flatcontainer/$id/$version/$id.nuspec"
        if ! status=$(curl --silent --show-error --location --output /dev/null --write-out '%{http_code}' "$uri"); then
            exit 1
        fi
        case "$status" in
            200) echo "$id $version is already published. Bump AnalyzerContractsVersionPrefix." >&2; exit 1 ;;
            404) echo "$id $version is not published." ;;
            *) echo "Cannot check $id $version. HTTP $status." >&2; exit 1 ;;
        esac
    done
    exit 0
fi

dotnet restore "$project" 2>/dev/null

if [ $? -eq 0 ]; then
    package=$(cat Version.txt)
    echo "Package restore succeeded for '${package}', expected to fail." >&2
    echo "This usually means that the package has been already published." >&2
    echo "Please, bump the version to fix this failure." >&2
    exit 1
fi
