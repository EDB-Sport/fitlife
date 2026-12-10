#!/usr/bin/env bash
# When the Azure container group stops (issue #651): a deploy never stays up longer than 30 minutes.
#   wait <deploy started> <now>
#       Prints the seconds deploy.yml's last step sleeps before it stops the group: 30 minutes after the deploy
#       started, and 0 when that time has passed.
#   sweep <container state> <last deploy finished, or empty> <now>
#       azure-sweep.yml's decision, one line: "stop: <why>" when the group is Running and no deploy finished in the last
#       30 minutes, otherwise "skip: <why>". A deploy that finished less than 30 minutes ago is left to its own stop step.
# Times are seconds since the epoch (date +%s), so the script needs no date parsing and runs the same everywhere.
# Exit code 0 for an answer, 2 for a call that is wrong. Tests: tools/ci/azure-stop-plan.test.sh.
set -uo pipefail

up_seconds=1800 # 30 minutes

usage() {
  echo "usage: azure-stop-plan.sh wait <deploy started> <now> | sweep <state> <last deploy finished or empty> <now>"
  exit 2
}

# seconds <value>: refuses anything but a whole number of seconds
seconds() {
  case $1 in
    '' | *[!0-9]*)
      echo "azure-stop-plan.sh: not a number of seconds: $1"
      exit 2
      ;;
  esac
}

case ${1-} in
  wait)
    [ "$#" -eq 3 ] || usage
    seconds "$2"
    seconds "$3"
    left=$((up_seconds - ($3 - $2)))
    if [ "$left" -lt 0 ]; then
      left=0
    fi
    echo "$left"
    ;;
  sweep)
    [ "$#" -eq 4 ] || usage
    state=$2
    if [ -z "$state" ]; then
      echo "azure-stop-plan.sh: no container state"
      exit 2
    fi
    seconds "$4"
    if [ "$state" != "Running" ]; then
      echo "skip: the container group is $state, not Running"
      exit 0
    fi
    if [ -z "$3" ]; then
      echo "stop: the container group is Running and no deploy is on record"
      exit 0
    fi
    seconds "$3"
    ago=$((($4 - $3) / 60))
    if [ $(($4 - $3)) -lt "$up_seconds" ]; then
      echo "skip: the last deploy finished $ago minutes ago, and its own stop step stops the group 30 minutes after it started"
    else
      echo "stop: the container group is Running and the last deploy finished $ago minutes ago"
    fi
    ;;
  *) usage ;;
esac
