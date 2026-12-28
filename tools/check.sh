#!/usr/bin/env bash
# Checks what you are working on. It builds and stops if that fails, so that no test runs on programs from before. Then it runs side by
# side the quick tests of the structure, the test projects, and the check of the format, and shows the output of those that fail.
# Usage: tools/check.sh [test project]...   such as tools/check.sh Ore.AI.Tests
# Without a name it takes the test projects of the modules that changed since main. The format is checked in the C# files that changed,
# or in the named projects and their modules where there is no git.
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
projects=("$@")
sources=()
if git rev-parse --git-dir > /dev/null 2>&1; then
    mapfile -t changed < <({ git diff --name-only --diff-filter=d "$(git merge-base main HEAD)"; git ls-files --others --exclude-standard; } | sort -u)
    mapfile -t sources < <(printf '%s\n' "${changed[@]}" | grep '\.cs$' || true)
    if [[ $# -eq 0 ]]; then
        # The scenes hold the budgets of a step, which a change to any module that runs in a step can break.
        mapfile -t projects < <(printf '%s\n' "${changed[@]}" | awk -F/ '
            $1 == "src" { print $2 ".Tests" }
            $1 == "src" && $2 != "Ore.Presentation" && $2 != "Ore.Godot" && $2 !~ /\.Compiler$/ { print "Ore.Scenes.Tests" }
            $1 == "tests" && $2 ~ /\.Tests$/ { print $2 }' | sort -u | while read -r name; do [[ -f tests/$name/$name.csproj ]] && echo "$name"; done)
    fi
else
    [[ $# -gt 0 ]] || { echo "check: name a test project, since there is no git here to see what changed" >&2; exit 2; }
    for project in "$@"; do sources+=("src/${project%.Tests}/" "tests/$project/"); done
fi
for project in "${projects[@]}"; do
    [[ -d tests/$project ]] || { echo "check: there is no tests/$project" >&2; exit 2; }
done

dotnet build -nologo -v quiet

logs="$(mktemp -d)"
trap 'rm -rf "$logs"' EXIT
declare -A running=()
start() {
    "${@:2}" > "$logs/$1" 2>&1 &
    running[$1]=$!
}
start structure dotnet test --no-build --project tests/Ore.Architecture.Tests --filter 'TestCategory!=Slow'
for project in "${projects[@]}"; do
    if [[ $project == Ore.Godot.Tests ]]; then
        echo "check: not run: $project, which runs inside Godot, see AGENTS.md"
    else
        start "$project" dotnet test --no-build --project "tests/$project"
    fi
done
((${#sources[@]} == 0)) || start format dotnet format --verify-no-changes --include "${sources[@]}"
failed=()
for name in "${!running[@]}"; do
    if wait "${running[$name]}"; then
        echo "check: $name passed$(sed -nE 's/^ *(total|skipped): ([0-9]+)$/, \1 \2/p' "$logs/$name" | tr -d '\n')"
    else
        failed+=("$name")
        cat "$logs/$name"
    fi
done
((${#failed[@]} == 0)) || { echo "check: FAILED: ${failed[*]}" >&2; exit 1; }
echo "check: all passed"
