#!/usr/bin/env bash
# Publishes the database as the latest release (docs/STORAGE.md), if it changed since download-database.sh or since the
# last time this script published it. Run from the root of the repository, with out/iod built, by one job at a time.
#
#   publish-database.sh           the end of an update
#   publish-database.sh partial   after a long step: if the update stops later, that step is not lost
#
#   GH_TOKEN, GITHUB_REPOSITORY   as GitHub Actions sets them
#   ALLOW_DROPS                   "true" to publish even if data went missing since the previous version
#
# Any error stops it before the new version becomes the latest: the previous one stays. database/tags lists what was
# published, database/partial the partial versions among them.
set -euo pipefail

kind=${1:-final}
file=italian-open-data.sqlite
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# The update may save again meanwhile, putting a new file in the place of this one: this name stays on the version found now.
now=$(mktemp -u database/publishing.XXXXXX)
ln "database/$file" "$now"
trap 'rm -rf "$work" "$now"' EXIT

if cmp -s database/published.sqlite "$now"; then
  echo "The database did not change: nothing to publish."
  publish=false
else
  publish=true
fi

# Every release with its tag, id and state: a request that fails stops the script, and is not taken for "no release".
gh api --paginate "repos/$GITHUB_REPOSITORY/releases?per_page=100" --jq '.[] | "\(.tag_name) \(.id) \(.draft)"' > "$work/releases"
awk '$3 == "false" && $1 ~ /^data-[0-9]+-[0-9]+$/ { print $1 }' "$work/releases" | sort > "$work/tags"

if [ "$publish" = true ]; then
  # Drafts left by a run that stopped halfway: nobody has ever seen them.
  while read -r old id draft; do
    if [ "$draft" = true ] && [[ "$old" =~ ^data-[0-9]{8}-[0-9]{4}$ ]]; then
      echo "Deleting the unfinished draft $old"
      gh api -X DELETE "repos/$GITHUB_REPOSITORY/releases/$id"
    fi
  done < "$work/releases"

  # Built on a version that is no longer the latest, it would undo what the other one added.
  if [ "$(tail -n 1 "$work/tags")" != "$(cat database/published.tag)" ]; then
    echo "::error::$(tail -n 1 "$work/tags") was published while this update worked on $(cat database/published.tag)" >&2
    exit 1
  fi

  options=()
  if [ "${ALLOW_DROPS:-false}" = true ]; then
    options+=(--allow-drops yes)
  fi
  ./out/iod compare database/published.sqlite "$now" "${options[@]}"

  # The name has the minute: a version published in this same minute has it already.
  tag="data-$(date -u +%Y%m%d-%H%M)"
  while grep -qx "$tag" "$work/tags"; do
    sleep 5
    tag="data-$(date -u +%Y%m%d-%H%M)"
  done

  title="Data, $(date -u '+%F %H:%M') UTC"
  if [ "$kind" = partial ]; then
    title="$title (update in progress)"
  fi
  commit=$(git rev-parse HEAD)
  mkdir "$work/new"
  gzip -n -c "$now" > "$work/new/$file.gz"
  (cd "$work/new" && sha256sum "$file.gz" > SHA256SUMS)
  cat > "$work/notes.md" <<NOTES
The index as an SQLite database, written by the program at commit $commit.

Unpack \`$file.gz\` and open it with any SQLite program. What the tables hold: [docs/STORAGE.md](https://github.com/$GITHUB_REPOSITORY/blob/main/docs/STORAGE.md). Data under CC BY 4.0 ([license](https://github.com/$GITHUB_REPOSITORY/blob/main/LICENSE-DATA)).
NOTES

  # A draft until every file is there, then the latest: nobody downloads half a version.
  gh release create "$tag" --repo "$GITHUB_REPOSITORY" --draft --title "$title" \
    --notes-file "$work/notes.md" "$work/new/$file.gz" "$work/new/SHA256SUMS"
  gh release edit "$tag" --repo "$GITHUB_REPOSITORY" --draft=false --latest
  echo "Published $tag"
  cp "$now" database/published.sqlite
  echo "$tag" > database/published.tag
  echo "$tag" >> database/tags
  echo "$tag" >> "$work/tags"
  if [ "$kind" = partial ]; then
    echo "$tag" >> database/partial
  fi
fi

if [ "$kind" = partial ]; then
  exit 0
fi

# The partial versions of this update, now that the whole one is out, and the old versions, each with its tag. A failure
# here is said, and tried again next time.
latest=$(cat database/published.tag)
{ cat database/partial 2>/dev/null || true; ./out/iod expired < "$work/tags"; } | sort -u | grep -vx "$latest" > "$work/expired" || true
while read -r old; do
  echo "Deleting the old version $old"
  gh release delete "$old" --repo "$GITHUB_REPOSITORY" --yes --cleanup-tag < /dev/null \
    || echo "::warning::could not delete $old: the next update tries again"
done < "$work/expired"
rm -f database/partial
