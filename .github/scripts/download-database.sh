#!/usr/bin/env bash
# Downloads the latest version of the database (docs/STORAGE.md) and checks it. Run from the root of the repository.
#
#   GH_TOKEN, GITHUB_REPOSITORY   as GitHub Actions sets them
#
# Writes, in database/ (never committed):
#   italian-open-data.sqlite   the copy to work on
#   published.sqlite           the same, to compare with later
#   published.tag              its release
set -euo pipefail

file=italian-open-data.sqlite
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# A request that fails stops the script, and is not taken for "no release". Drafts are unfinished versions.
gh api --paginate "repos/$GITHUB_REPOSITORY/releases?per_page=100" --jq '.[] | select(.draft | not) | .tag_name' > "$work/tags"
tag=$(grep -E '^data-[0-9]{8}-[0-9]{4}$' "$work/tags" | sort | tail -n 1 || true)
if [ -z "$tag" ]; then
  echo "::error::there is no published version of the database" >&2
  exit 1
fi

gh release download "$tag" --repo "$GITHUB_REPOSITORY" --dir "$work" --pattern "$file.gz" --pattern SHA256SUMS
(cd "$work" && sha256sum --check SHA256SUMS && gunzip "$file.gz")
mkdir -p database
cp "$work/$file" database/published.sqlite
mv "$work/$file" "database/$file"
echo "$tag" > database/published.tag
echo "Downloaded $tag"
