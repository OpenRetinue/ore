#!/usr/bin/env bash
# Tells whether steps have become slower: builds a commit and what is in the working tree, and plays the same scenes with both, step by
# step in turns, so that other work on the machine slows both. It ends with exit code 1 when a scene became more than 3 % slower,
# since less than that cannot be told from chance. A change that makes the scenes play differently cannot be judged this way.
# Usage: tools/compare.sh [commit, where the branch left main if none] [scene people]...   such as tools/compare.sh HEAD~1 Battle 200
set -euo pipefail
cd -- "$(git rev-parse --show-toplevel)"
base="${1:-$(git merge-base main HEAD)}"
scenes=("${@:2}")
((${#scenes[@]} > 0)) || scenes=(Battle 200 Company 100 Volley 200 Spells 120)
((${#scenes[@]} % 2 == 0)) || { echo "compare: name a number of people after each scene" >&2; exit 2; }

work="$(mktemp -d)"
trap 'git worktree remove --force "$work/tree" 2> /dev/null || true; rm -rf "$work"' EXIT
git worktree add --quiet --detach "$work/tree" "$base"
project=benchmarks/Ore.Benchmarks
dotnet build "$work/tree/$project" -c Release -nologo -v quiet -o "$work/before"
dotnet build "$project" -c Release -nologo -v quiet -o "$work/after"

# Without tiers, since a method that is compiled again in one of the builds would count as a difference.
export DOTNET_TieredCompilation=0
status=0
for ((at = 0; at < ${#scenes[@]}; at += 2)); do
    dotnet "$work/after/Ore.Benchmarks.dll" --compare "$work/before" "$work/after" "${scenes[at]}" "${scenes[at + 1]}" || status=1
done
exit "$status"
