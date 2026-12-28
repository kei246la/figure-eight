#!/bin/bash
# Puts this folder, the build steps and the download page (mac/page.md) on the public page:  windows/push.sh "What changed"  (add "page" to update the page's text too)
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; cd "$tmp"; gh repo clone kei246la/figure-eight r -- -q --depth 1; cd r
mkdir -p .github/workflows; rsync -a --delete --exclude build.yml --exclude .DS_Store "$here/" windows/; cp "$here/build.yml" .github/workflows/windows.yml; if [ "${2:-}" = page ]; then cp "$here/../mac/page.md" README.md; fi
if grep -rnE "/User[s]/|@gmai[l]" . --exclude-dir=.git; then echo "Something private is in the lines above"; exit 1; fi
git add -A; if git diff --cached --quiet; then echo "Nothing new"; exit; fi
git -c user.name=kei246la -c user.email=281926000+kei246la@users.noreply.github.com commit -qm "$1"; git push -q; git show --stat --format=%s | tail -12
