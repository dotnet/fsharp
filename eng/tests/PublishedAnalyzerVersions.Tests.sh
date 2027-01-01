#!/usr/bin/env bash
set -euo pipefail

check="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../buildtools/checkpackages" && pwd)/check.sh"
dotnet() { echo 0.9.0; }
curl() {
    if [[ "${!#}" == *fsharp.analyzers.cli* ]]; then
        printf '%s' "$http_status"
    else
        printf 404
    fi
}
export -f dotnet curl

for http_status in 404 200 503; do
    export http_status
    if output=$(bash "$check" analyzers 2>&1); then actual=0; else actual=$?; fi
    expected=1
    if [[ "$http_status" == 404 ]]; then expected=0; fi
    if [[ "$actual" != "$expected" ]]; then
        echo "$output" >&2
        exit 1
    fi
done

echo 'Published analyzer version checks passed.'
