#!/usr/bin/env bash
# Regenerates Warehouse.ApiClient from the Suki spec pinned in api-contract.json (ADR 0004).
#   scripts/generate-client.sh          fetch the pinned spec, regenerate
#   scripts/generate-client.sh --check  the same, then fail if anything differs from git (CI)
#   scripts/generate-client.sh --ref main         Suki's spec at another ref, e.g. its main (the drift job, test 10)
#   scripts/generate-client.sh --spec-file PATH   a spec on disk, e.g. one a Suki branch is changing
set -euo pipefail

check=false ref_override="" spec_file=""
while [[ $# -gt 0 ]]; do
    case "$1" in
        --check) check=true ;;
        --ref) ref_override="$2"; shift ;;
        --spec-file) spec_file="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"; shift ;;
        *) echo "Unknown option: $1" >&2; exit 2 ;;
    esac
    shift
done

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
contract=api-contract.json
read_json() { python3 -c "import json,sys; print(json.load(open('$contract'))$1)"; }

repo="$(read_json "['repository']")"
ref="${ref_override:-$(read_json "['ref']")}"
spec="$(read_json "['spec']")"
mapfile -t include < <(python3 -c "import json; print('\n'.join(json.load(open('$contract'))['include']))")

if [[ -n "$spec_file" ]]; then
    cp "$spec_file" contract/openapi.json
else
    curl -sSfL "https://raw.githubusercontent.com/$repo/$ref/$spec" -o contract/openapi.json
fi

out=src/Warehouse.ApiClient/Generated
rm -rf "$out"
args=()
for path in "${include[@]}"; do args+=(--include-path "$path"); done

dotnet tool restore >/dev/null
dotnet kiota generate --language CSharp --openapi contract/openapi.json --output "$out" \
    --class-name SukiClient --namespace-name Warehouse.ApiClient \
    --exclude-backward-compatible --clean-output --log-level Error "${args[@]}"

# The lock file records absolute paths and the tool version's timestamp; keep it stable.
python3 - "$out/kiota-lock.json" <<'PY'
import json, sys
p = sys.argv[1]; d = json.load(open(p))
d["descriptionLocation"] = "../../../contract/openapi.json"
json.dump(d, open(p, "w"), indent=2); open(p, "a").write("\n")
PY

if $check; then
    if ! git diff --exit-code --stat -- contract "$out" || [[ -n "$(git status --porcelain -- contract "$out")" ]]; then
        echo "The generated client differs from api-contract.json's spec. Run make client and commit." >&2
        exit 1
    fi
    echo "Generated client matches $repo@$ref."
fi
