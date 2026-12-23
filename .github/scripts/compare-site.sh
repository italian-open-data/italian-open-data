#!/usr/bin/env bash
# Builds the database, then the site twice, from the files of the repository and from the database, and stops if any page
# differs (docs/STORAGE.md, step 4). Run from the root of the repository, with out/iod built; it changes nothing there.
set -euo pipefail

root=$PWD
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# Two folders to write in, with links to what each may read: the second has the catalog and the database, not the data.
mkdir "$work/files" "$work/database"
for folder in catalog corrections territories survey discoveries observations state scores; do
  ln -s "$root/$folder" "$work/files/$folder"
done
ln -s "$root/catalog" "$work/database/catalog"
cp README.md README.it.md "$work/files"
cp README.md README.it.md "$work/database"

"$root/out/iod" site --root "$work/files" > "$work/files.log" 2>&1 &
files=$!
"$root/out/iod" database --out "$work/built"
"$root/out/iod" site --root "$work/database" --database "$work/built/italian-open-data.sqlite"
if ! wait "$files"; then
  cat "$work/files.log"
  exit 1
fi

if ! diff -rq "$work/files" "$work/database" --exclude=catalog --exclude=corrections --exclude=territories --exclude=survey --exclude=discoveries \
    --exclude=observations --exclude=state --exclude=scores > "$work/differences"; then
  echo "::error::the site built from the database differs from the one built from the files in $(wc -l < "$work/differences") places"
  head -n 20 "$work/differences"
  first=$(sed -n 's/^Files \(.*\) and .* differ$/\1/p' "$work/differences" | head -n 1)
  if [ -n "$first" ]; then
    diff <(sed 's/></>\n</g' "$first") <(sed 's/></>\n</g' "$work/database/${first#"$work/files/"}") | cut -c 1-300 | head -n 20 || true
  fi
  exit 1
fi
echo "The site is the same from the files and from the database: $(find "$work/database/site" -type f | wc -l) files."
