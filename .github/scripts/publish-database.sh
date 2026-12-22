#!/usr/bin/env bash
# Builds the database from the files of the repository and publishes it as the latest release (docs/STORAGE.md).
# Run from the root of the repository, with out/iod built, by one job at a time.
#
#   GH_TOKEN, GITHUB_REPOSITORY   as GitHub Actions sets them
#   ALLOW_DROPS                   "true" to publish even if data went missing since the previous version
#
# Any error stops it before the new version becomes the latest: the previous one stays.
set -euo pipefail

file=italian-open-data.sqlite
commit=$(git rev-parse HEAD)
tag="data-$(date -u +%Y%m%d-%H%M)"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# Every release with its tag, id and state: a request that fails stops the script, and is not taken for "no release".
releases() {
  gh api --paginate "repos/$GITHUB_REPOSITORY/releases?per_page=100" --jq '.[] | "\(.tag_name) \(.id) \(.draft)"'
}

releases > "$work/releases"

# Drafts left by a run that stopped halfway: nobody has ever seen them.
while read -r old id draft; do
  if [ "$draft" = true ] && [[ "$old" =~ ^data-[0-9]{8}-[0-9]{4}$ ]]; then
    echo "Deleting the unfinished draft $old"
    gh api -X DELETE "repos/$GITHUB_REPOSITORY/releases/$id"
  fi
done < "$work/releases"

awk '$3 == "false" && $1 ~ /^data-[0-9]+-[0-9]+$/ { print $1 }' "$work/releases" | sort > "$work/tags"
previous=$(tail -n 1 "$work/tags")
options=()
if [ -n "$previous" ]; then
  echo "Previous version: $previous"
  gh release download "$previous" --repo "$GITHUB_REPOSITORY" --dir "$work" --pattern "$file.gz" --pattern SHA256SUMS
  (cd "$work" && sha256sum --check SHA256SUMS && gunzip "$file.gz")
  options+=(--previous "$work/$file")
  if [ "${ALLOW_DROPS:-false}" = true ]; then
    options+=(--allow-drops yes)
  fi
else
  echo "No previous version: this is the first."
fi

if [ "$previous" = "$tag" ]; then
  echo "error: $tag is already published" >&2
  exit 1
fi

./out/iod database --commit "$commit" "${options[@]}"

mkdir "$work/new"
gzip -n -c "database/$file" > "$work/new/$file.gz"
(cd "$work/new" && sha256sum "$file.gz" > SHA256SUMS)
cat > "$work/notes.md" <<NOTES
The index as an SQLite database, built from commit $commit.

Unpack \`$file.gz\` and open it with any SQLite program. What the tables hold: [docs/STORAGE.md](https://github.com/$GITHUB_REPOSITORY/blob/main/docs/STORAGE.md). Data under CC BY 4.0 ([license](https://github.com/$GITHUB_REPOSITORY/blob/main/LICENSE-DATA)).
NOTES

# A draft until every file is there, then the latest: nobody downloads half a version.
gh release create "$tag" --repo "$GITHUB_REPOSITORY" --draft --title "Data, $(date -u '+%F %H:%M') UTC" \
  --notes-file "$work/notes.md" "$work/new/$file.gz" "$work/new/SHA256SUMS"
gh release edit "$tag" --repo "$GITHUB_REPOSITORY" --draft=false --latest
echo "Published $tag"

# The old versions, each with its tag. The new one is out already: a failure here is said, and tried again next time.
echo "$tag" >> "$work/tags"
./out/iod expired < "$work/tags" > "$work/expired"
while read -r old; do
  echo "Deleting the old version $old"
  gh release delete "$old" --repo "$GITHUB_REPOSITORY" --yes --cleanup-tag < /dev/null \
    || echo "::warning::could not delete $old: the next update tries again"
done < "$work/expired"
