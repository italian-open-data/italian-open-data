#!/usr/bin/env bash
# Reads what is due, step after step, in one command: the database is read once and saved once, and with little to do that is
# most of the time. Every 20 minutes, once a step ends, it is saved and published while the work goes on: an update that stops loses
# only what came after.
# Run from the root of the repository, with out/iod built and the database downloaded, by one job at a time.
#
#   update-index.sh <steps to skip>   1 when the survey was already done
#
#   RUN                               what every command of this update has in common: --run <number> --commit <id>
#   PUBLISH                           "true" to publish the partial versions; the last one is left to publish-database.sh
#   GH_TOKEN, GITHUB_REPOSITORY, ALLOW_DROPS   for publish-database.sh; the program never sees the token
#
# Everything it prints goes to work.log too.
set -euo pipefail

skip=${1:-0}

# --pages: meanwhile it reads the pages that a ministry has for each municipality, and the files of the national portals,
# one every two seconds on each site, as long as the steps last.
# --slow: the platforms that want 20 seconds between two requests (Halley) are read while the other steps work, for an hour at
# least; and so are their links, one at a time for each provider, for a quarter of an hour at least.
# The links take as long as the publications, so they are three steps: each goes on from the links the one before did not reach.
steps=(
  survey --max-age 30 --budget 45 --pages yes
  then discover --max-age 30 --budget 60 --slow 60
  then apply
  then transit --max-age 7 --budget 10
  then national --max-age 7 --budget 10
  then services --max-age 30 --budget 10
  then check --max-age 7 --max-age-stable 30 --budget 40 --slow 15
  then check --max-age 7 --max-age-stable 30 --budget 40 --slow 15
  then run --max-age 7 --max-age-stable 30 --budget 40 --slow 15
)

publish() {
  if [ "${PUBLISH:-false}" = true ]; then
    # If a partial version cannot be published the work goes on: the last step publishes it all, or says why not.
    .github/scripts/publish-database.sh partial || echo "::warning::could not publish the update in progress"
  fi
}

# The program goes on while a version is published, one at a time: publish-database.sh works on the version it finds.
follow() {
  local publishing=
  while IFS= read -r line; do
    printf '%s\n' "$line"
    if [ "$line" = "iod: saved, and going on" ]; then
      [ -z "$publishing" ] || wait "$publishing"
      publish &
      publishing=$!
    fi
  done
  [ -z "$publishing" ] || wait "$publishing"
}

# shellcheck disable=SC2086 # RUN is several words
if ! env -u GH_TOKEN ./out/iod "${steps[@]}" ${RUN:-} --save-after 20 --skip "$skip" 2>&1 | follow | tee -a work.log; then
  publish # what the steps before the failure learned is in the database
  exit 1
fi
