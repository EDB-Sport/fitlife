#!/usr/bin/env bash
# Tests for tools/ci/prepare-release.sh (issue #342): the versions a release/x.y.z branch raises, in a throwaway git
# repo with three services released at 1.0.0. The fixtures: one changed service; a libs/ change that hits two
# services; a breaking API change (forces MAJOR, the same rule as tools/ci/release-gate.sh). After each run only
# .csproj files changed, tools/ci/release-gate.sh passes, and tools/ci/check-pr-body.sh accepts the PR body it prints.
# Then the wrong inputs, and the job in .github/workflows/prepare-release.yml (needs PyYAML, like the other workflow tests).
# Needs git and Docker (the gate and the breaking-change check run oasdiff from its image).
# Usage: tools/ci/prepare-release.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
repo=$(mktemp -d)
trap 'rm -rf "$repo"' EXIT
failures=0
get_op='{"get":{"responses":{"200":{"description":"OK"}}}}'

pass_or_fail() { # pass_or_fail <description> <exit code of the check>
  if [ "$2" -eq 0 ]; then
    echo "PASS  $1"
  else
    echo "FAIL  $1 (script exit $status)"
    test_report_tail out "$out"
    test_report_tail err "$err"
    failures=$((failures + 1))
  fi
}
has() { grep -qF -- "$2" <<<"$1"; }
succeeded() { [ "$status" -eq 0 ]; }

# service <Name> <version> [<ProjectReference Include>]: writes src/<Name>/<Name>.csproj
service() {
  mkdir -p "$repo/src/$1"
  {
    printf '<Project Sdk="Microsoft.NET.Sdk.Web">\n  <PropertyGroup>\n    <Version>%s</Version>\n  </PropertyGroup>\n' "$2"
    [ -z "${3:-}" ] || printf '  <ItemGroup>\n    <ProjectReference Include="%s" />\n  </ItemGroup>\n' "$3"
    printf '</Project>\n'
  } >"$repo/src/$1/$1.csproj"
}
version_is() { [ "$(version_of "$1")" = "$2" ]; } # version_is <Name> <version>: a function, so $? after it is a command (SC2319)
version_of() { sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$repo/src/$1/$1.csproj"; }
# err_file_is_new <first> <second>: the second run wrote stderr to a file of its own (#1197); a function, so $? after it is a command (SC2319)
err_file_is_new() { [ -n "$2" ] && [ "$1" != "$2" ]; }
contract() {
  printf '{"openapi":"3.1.1","info":{"title":"t","version":"1.0.0"},"paths":%s}\n' "$2" >"$repo/contracts/openapi/$1.json"
}
commit() { git -C "$repo" add -A && git -C "$repo" commit -qm "$1"; }

# fresh <branch>: a develop branch from the 1.0.0 release, with no change left over from the case before
fresh() {
  git -C "$repo" checkout -qf -B "$1" v1.0.0
  git -C "$repo" clean -qfd
}

# run <args>: runs the script in the repo; the PR body (stdout) in $out, the rest in $err, and the path of the file
# that held the rest in $err_file (a fresh file per run, so two copies of this test can run at once, #1197)
run() {
  err_file=$(mktemp)
  out=$(cd "$repo" && tools/ci/prepare-release.sh "$@" 2>"$err_file")
  status=$?
  err=$(cat "$err_file")
  rm -f "$err_file"
}

# raised_only <csproj>...: exactly these files changed in the working tree, and nothing else
raised_only() {
  local expected actual
  expected=$(printf '%s\n' "$@" | sort)
  actual=$(git -C "$repo" status --porcelain | sed 's/^...//' | sort)
  [ "$expected" = "$actual" ]
}

# gate_passes <release>: tools/ci/release-gate.sh passes on the raised versions, committed on release/<release>
gate_passes() {
  local gate_out
  git -C "$repo" checkout -q -B "release/$1" && commit "raise the versions for $1"
  gate_out=$(cd "$repo" && HEAD_REF="release/$1" tools/ci/release-gate.sh 2>&1) || { err="$gate_out"; return 1; }
}

body_accepted() { # body_accepted <release>: tools/ci/check-pr-body.sh accepts $out on release/<release>
  PR_BODY="$out" HEAD_REF="release/$1" PR_AUTHOR="fitlife-release-bot[bot]" bash "$here/check-pr-body.sh" >/dev/null 2>&1
}

git -C "$repo" init -q
git -C "$repo" config user.email test@example.invalid
git -C "$repo" config user.name test
mkdir -p "$repo/tools/ci" "$repo/contracts/openapi" "$repo/libs/FitLife.Shared"
for script in prepare-release.sh release-gate.sh oasdiff-breaking.sh events-breaking.sh services.sh changes.sh; do
  cp "$here/$script" "$repo/tools/ci/" 2>/dev/null
done
echo '<Project Sdk="Microsoft.NET.Sdk" />' >"$repo/libs/FitLife.Shared/FitLife.Shared.csproj"
service BookingService 1.0.0 '$(RepoRoot)libs/FitLife.Shared/FitLife.Shared.csproj'
service MembershipService 1.0.0 '..\..\libs\FitLife.Shared\FitLife.Shared.csproj'
service MemberPortal.Web 1.0.0
contract bookingservice "{\"/classes\":$get_op,\"/reservations\":$get_op}"
commit "release 1.0.0"
for tag in bookingservice/v1.0.0 membershipservice/v1.0.0 memberportal/v1.0.0 v1.0.0; do
  git -C "$repo" tag "$tag"
done

# 0. The err file is unique per run, never a fixed path that two copies of this test would share (#1197): a second
# run gets a file of its own. `run 1.1` is invalid input, so the script stops before it reads the repo.
run 1.1
first_err_file=${err_file:-}
run 1.1
pass_or_fail "the err file is unique per run: a second run gets its own file" \
  "$(err_file_is_new "$first_err_file" "${err_file:-}"; echo $?)"

# 1. One changed service: only its version is raised, by the default bump
fresh develop-1
echo "// change" >"$repo/src/BookingService/Reservations.cs"; commit "booking change"
run 1.1.0 minor
pass_or_fail "one changed service: it exits 0" "$status"
pass_or_fail "one changed service: its MINOR is raised" "$(version_is BookingService 1.1.0; echo $?)"
pass_or_fail "one changed service: only its .csproj changed" "$(raised_only src/BookingService/BookingService.csproj; echo $?)"
pass_or_fail "the body lists service, old and new version" "$(has "$out" '| BookingService | 1.0.0 | 1.1.0 |'; echo $?)"
pass_or_fail "the body names the oasdiff result of a service with a contract" "$(has "$out" 'no breaking change since bookingservice/v1.0.0'; echo $?)"
pass_or_fail "the body lists an unchanged service as unchanged" "$(has "$out" '| MembershipService | 1.0.0 | 1.0.0 (unchanged) |'; echo $?)"
pass_or_fail "the body names the release" "$(has "$out" 'release 1.1.0'; echo $?)"
pass_or_fail "tools/ci/check-pr-body.sh accepts the body" "$(body_accepted 1.1.0; echo $?)"
pass_or_fail "one changed service: tools/ci/release-gate.sh passes" "$(gate_passes 1.1.0; echo $?)"

# 2. A libs/ change that hits two services: both raised, one by its own bump, the portal not at all
fresh develop-2
echo "// change" >"$repo/libs/FitLife.Shared/Shared.cs"; commit "shared lib change"
run 1.1.0 patch MembershipService=minor
pass_or_fail "a libs/ change: it exits 0" "$status"
pass_or_fail "a libs/ change: the first service gets the default bump" "$(version_is BookingService 1.0.1; echo $?)"
pass_or_fail "a libs/ change: the second service gets its own bump" "$(version_is MembershipService 1.1.0; echo $?)"
pass_or_fail "a libs/ change: only the two services' .csproj changed" \
  "$(raised_only src/BookingService/BookingService.csproj src/MembershipService/MembershipService.csproj; echo $?)"
pass_or_fail "a libs/ change: the body says which shared code changed" "$(has "$out" 'libs/FitLife.Shared'; echo $?)"
pass_or_fail "a libs/ change: tools/ci/release-gate.sh passes" "$(gate_passes 1.1.0; echo $?)"

fresh develop-2b
echo "// change" >"$repo/libs/FitLife.Shared/Shared.cs"; commit "shared lib change"
run 1.1.0 membershipservice=minor bookingservice=patch
pass_or_fail "a service's bump can name its tag prefix, and no default bump is needed when each changed service has one" \
  "$(succeeded && version_is BookingService 1.0.1 && version_is MembershipService 1.1.0; echo $?)"

# 3. A breaking API change: MAJOR, whatever bump was asked for
fresh develop-3
echo "// no more reservations" >"$repo/src/BookingService/Reservations.cs"
contract bookingservice "{\"/classes\":$get_op}"; commit "remove an endpoint"
run 1.1.0 minor
pass_or_fail "a breaking API change: it exits 0" "$status"
pass_or_fail "a breaking API change forces MAJOR" "$(version_is BookingService 2.0.0; echo $?)"
pass_or_fail "a breaking API change: the body says MAJOR was forced" "$(has "$out" 'breaking change since bookingservice/v1.0.0: MAJOR'; echo $?)"
pass_or_fail "a breaking API change: the body shows what oasdiff found" "$(has "$out" '/reservations'; echo $?)"
pass_or_fail "a breaking API change: tools/ci/release-gate.sh passes" "$(gate_passes 1.1.0; echo $?)"

# Wrong inputs: exit non-zero and change nothing
fresh develop-4
echo "// change" >"$repo/src/BookingService/Reservations.cs"; commit "booking change"
wrong() { # wrong <description> <expected message> <args>...
  local description=$1 message=$2
  shift 2
  run "$@"
  pass_or_fail "$description" "$([ "$status" -ne 0 ] && has "$err" "$message" && raised_only; echo $?)"
}
wrong "a release number that isn't x.y.z fails" "x.y.z" 1.1 minor
wrong "a bump that isn't patch, minor or major fails" "patch, minor or major" 1.1.0 huge
wrong "a bump for a service that doesn't exist fails" "NoSuchService" 1.1.0 minor NoSuchService=patch
wrong "a bump for an unchanged service fails" "MembershipService is unchanged" 1.1.0 minor MembershipService=patch
wrong "a changed service without a bump fails" "BookingService changed" 1.1.0
wrong "a release that is already tagged fails" "v1.0.0" 1.0.0 minor
fresh develop-5
wrong "nothing changed since the tags fails" "Nothing changed" 1.1.0 minor

# The workflow in .github/workflows/prepare-release.yml
file="$(git -C "$here" rev-parse --show-toplevel)/.github/workflows/prepare-release.yml"
if ! python3 -I -c 'import yaml' 2>/dev/null; then
  if [ "${CI:-}" = true ]; then
    echo "FAIL  PyYAML is not installed, so the prepare-release.yml cases can't run in CI (pip install pyyaml)"
    failures=$((failures + 1))
  else
    echo "SKIP: PyYAML not installed (pip install pyyaml): prepare-release.yml not checked"
  fi
elif [ ! -f "$file" ]; then
  echo "FAIL  .github/workflows/prepare-release.yml exists"
  failures=$((failures + 1))
else
  python3 -I - "$file" <<'PY' || failures=$((failures + 1))
import re
import sys
import yaml

with open(sys.argv[1], encoding="utf-8") as f:
    workflow = yaml.safe_load(f)

failures = []

def check(ok, message):
    print(("PASS  " if ok else "FAIL  ") + message)
    if not ok:
        failures.append(message)

# PyYAML reads the key "on" as True
triggers = workflow.get("on", workflow.get(True)) or {}
check(list(triggers) == ["workflow_dispatch"], "it runs only when a person starts it (workflow_dispatch)")
inputs = (triggers.get("workflow_dispatch") or {}).get("inputs") or {}
check(inputs.get("release", {}).get("required") is True, "the release number x.y.z is a required input")
check(inputs.get("bump", {}).get("options") == ["patch", "minor", "major"], "the default bump is a choice of patch, minor or major")
check("bumps" in inputs, "an input takes a bump per service")
check(workflow.get("permissions") == {"contents": "read"}, "GITHUB_TOKEN only reads")
jobs = workflow.get("jobs") or {}
check(len(jobs) == 1, "one job")
job = next(iter(jobs.values()), {})
steps = job.get("steps") or []
token = next((s for s in steps if str(s.get("uses", "")).startswith("actions/create-github-app-token@")), None)
check(token is not None, "a step gets a token from actions/create-github-app-token")
token_in = (token or {}).get("with") or {}
check(token_in.get("client-id") == "${{ vars.RELEASE_BOT_CLIENT_ID }}", "the token uses client-id from vars.RELEASE_BOT_CLIENT_ID")
check(token_in.get("private-key") == "${{ secrets.RELEASE_BOT_PRIVATE_KEY }}", "the token uses private-key from secrets.RELEASE_BOT_PRIVATE_KEY")
check("app-id" not in token_in, "the token step doesn't use the legacy app-id")
check("owner" not in token_in and "repositories" not in token_in, "owner and repositories are empty, so the token covers only this repo")
permissions = {k: v for k, v in token_in.items() if k.startswith("permission-")}
check(permissions == {"permission-contents": "write", "permission-pull-requests": "write"},
      f"the token asks for contents write and pull-requests write, no more (no workflows) (got {permissions})")
token_ref = "${{ steps.%s.outputs.token }}" % (token or {}).get("id", "<no id>")
checkout = next((s for s in steps if str(s.get("uses", "")).startswith("actions/checkout@")), None)
checkout_in = (checkout or {}).get("with") or {}
check(checkout_in.get("ref") == "develop", "it checks out develop")
check(str(checkout_in.get("fetch-depth")) == "0", "it fetches the history and tags (fetch-depth 0)")
check(checkout_in.get("token") == token_ref, "the push uses the App token, so the release branch's checks run")
check(steps.index(token) < steps.index(checkout) if token and checkout else False, "the token step comes before the checkout")
runs = "\n".join(str(s.get("run", "")) for s in steps)
check('git switch -c "release/$RELEASE"' in runs, "it creates release/x.y.z from develop")
check("tools/ci/prepare-release.sh" in runs, "it runs tools/ci/prepare-release.sh")
check("${{" not in runs, "no ${{ }} in a run script: inputs come in through env")
check(".csproj" in runs and "git diff --cached --name-only" in runs, "it checks the commit changes only .csproj files")
check("--force" not in runs and " -f " not in runs, "it never force-pushes")
check("gh pr create" in runs and "--base main" in runs and "--body-file" in runs, "it opens the PR into main with the body file")
gh_step = next((s for s in steps if "gh pr create" in str(s.get("run", ""))), {})
check(((gh_step.get("env") or {}).get("GH_TOKEN")) == token_ref, "gh opens the PR with the App token, so the required checks run on it")
# The release commit's author is the App's bot user, which pushes it, not github-actions[bot] (#1017). The pinned
# create-github-app-token has the output app-slug but no user id, so the id comes from the API with the App token.
commit_step = next((s for s in steps if "git commit" in str(s.get("run", ""))), {})
commit_run, commit_env = str(commit_step.get("run", "")), commit_step.get("env") or {}
check("github-actions[bot]" not in runs, "the release commit isn't authored as github-actions[bot]")
check(commit_env.get("BOT_SLUG") == "${{ steps.%s.outputs.app-slug }}" % (token or {}).get("id", "<no id>"),
      "the commit step gets the App's slug from the token step (env BOT_SLUG)")
check(commit_env.get("GH_TOKEN") == token_ref, "the commit step asks the API with the App token")
check('gh api "users/${BOT_SLUG}[bot]" --jq .id' in commit_run, "the bot user's id comes from gh api users/<app-slug>[bot]")
check('git config user.name "${BOT_SLUG}[bot]"' in commit_run, "the author's name is <app-slug>[bot]")
check('git config user.email "${bot_id}+${BOT_SLUG}[bot]@users.noreply.github.com"' in commit_run,
      "the author's e-mail is <user-id>+<app-slug>[bot]@users.noreply.github.com")
check(re.search(r"\d{5,}\+", commit_run) is None, "no user id is hard-coded")
check(commit_run.find("git config user.email") < commit_run.find("git commit"), "the author is set before the commit")
sys.exit(1 if failures else 0)
PY
fi

exit $((failures > 0))
