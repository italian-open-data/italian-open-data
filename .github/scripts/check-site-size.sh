#!/usr/bin/env bash
# GitHub Pages accepts sites up to 1 GB. Warn while there is still time to act, and stop before a site too large replaces
# the one that is online (docs/ROADMAP.md, milestone 1c).
set -euo pipefail

bytes=$(du -sb site | cut -f1)
files=$(find site -type f | wc -l)
mb=$((bytes / 1000000))
echo "Site: $mb MB in $files files, on a limit of 1,000 MB." | tee -a "${GITHUB_STEP_SUMMARY:-/dev/null}"

if [ "$mb" -gt 800 ]; then
  echo "::error::The site is $mb MB, over our stop of 800 MB (GitHub Pages: 1 GB). The site online stays as it is."
  exit 1
elif [ "$mb" -gt 600 ]; then
  echo "::warning::The site is $mb MB: over 800 MB it is no longer published (GitHub Pages: 1 GB)."
fi
