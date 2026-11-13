#!/usr/bin/env bash
# THE build-and-test command for Turbo Skimmer.
#
#   bash scripts/ci/check.sh
#
# 1. Restores and builds the whole solution (Release). Warnings are errors.
# 2. Runs TurboSkimmer.Core.Tests.
# 3. On Windows (Git Bash, MSYS, Cygwin), also runs TurboSkimmer.Windows.Tests.
#    On Linux, prints a SKIPPED line for them.
# Every step that fails stops the script with a non-zero exit code.
# A test project that runs zero tests is a failure too.
#
# Agent Manager runs this script in docker/check.Dockerfile: as user 1000, in /work, without network.
set -euo pipefail

readonly SOLUTION="TurboSkimmer.sln"
readonly CONFIGURATION="Release"
readonly RESULTS_DIR="TestResults"

step() {
    printf '\n==> %s\n' "$*"
}

run() {
    printf '+ %s\n' "$*"
    "$@"
}

fail() {
    printf 'FAILED: %s\n' "$*" >&2
    exit 1
}

is_windows() {
    case "$(uname -s)" in
        MINGW* | MSYS* | CYGWIN*) return 0 ;;
        *) return 1 ;;
    esac
}

# User 1000 in the check container can have no home folder (HOME=/ or unset).
# dotnet and NuGet write caches under HOME and DOTNET_CLI_HOME, so both must be writable.
ensure_writable_home() {
    if [[ -z "${HOME:-}" || ! -d "${HOME}" || ! -w "${HOME}" ]]; then
        HOME="$(mktemp -d "${TMPDIR:-/tmp}/check-home.XXXXXX")"
        export HOME
        echo "HOME was not writable: using ${HOME}"
    fi
    if ! is_windows; then
        if [[ -z "${DOTNET_CLI_HOME:-}" || ! -d "${DOTNET_CLI_HOME}" || ! -w "${DOTNET_CLI_HOME}" ]]; then
            export DOTNET_CLI_HOME="${HOME}"
        fi
        echo "DOTNET_CLI_HOME=${DOTNET_CLI_HOME}"
    fi
}

# Reads one attribute of the <Counters> element in a TRX file. Prints nothing if it is missing.
trx_counter() {
    local name="$1" trx="$2"
    sed -n "s/.*<Counters[^>]*[[:space:]]${name}=\"\([0-9][0-9]*\)\".*/\1/p" "${trx}"
}

# Runs one test project and fails if a test fails or if it runs zero tests.
run_tests() {
    local project="$1" name="$2"
    local results="${RESULTS_DIR}/${name}"
    local trx="${results}/${name}.trx"

    step "Test ${name}"
    rm -rf "${results}"
    if ! run dotnet test "${project}" --configuration "${CONFIGURATION}" --no-build --nologo \
        --logger "trx;LogFileName=${name}.trx" --logger "console;verbosity=normal" \
        --results-directory "${results}"; then
        fail "tests failed in ${name}"
    fi

    [[ -f "${trx}" ]] || fail "${name} wrote no test results file (${trx})"
    local total executed passed failed
    total="$(trx_counter total "${trx}")"
    executed="$(trx_counter executed "${trx}")"
    passed="$(trx_counter passed "${trx}")"
    failed="$(trx_counter failed "${trx}")"
    [[ "${total}" =~ ^[0-9]+$ && "${executed}" =~ ^[0-9]+$ ]] || fail "cannot read the test counts in ${trx}"
    echo "${name}: total=${total} executed=${executed} passed=${passed} failed=${failed}"
    ((executed > 0)) || fail "${name} ran zero tests"
    ((failed == 0)) || fail "${name} has ${failed} failed tests"
}

main() {
    cd "$(dirname "${BASH_SOURCE[0]}")/../.."

    export DOTNET_CLI_TELEMETRY_OPTOUT=1
    export DOTNET_NOLOGO=1
    export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
    export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1
    # Without network the workload check prints "An issue was encountered verifying workloads". No workloads are used.
    export DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK=1

    step "Environment"
    ensure_writable_home
    echo "OS: $(uname -s), folder: $(pwd)"
    run dotnet --version

    step "Restore"
    run dotnet restore "${SOLUTION}" --disable-build-servers

    step "Build ${SOLUTION} (${CONFIGURATION})"
    run dotnet build "${SOLUTION}" --configuration "${CONFIGURATION}" --no-restore --nologo --disable-build-servers

    run_tests tests/TurboSkimmer.Core.Tests/TurboSkimmer.Core.Tests.csproj TurboSkimmer.Core.Tests

    if is_windows; then
        run_tests tests/TurboSkimmer.Windows.Tests/TurboSkimmer.Windows.Tests.csproj TurboSkimmer.Windows.Tests
    else
        step "Test TurboSkimmer.Windows.Tests"
        echo "SKIPPED: TurboSkimmer.Windows.Tests needs Windows"
    fi

    step "Check passed"
}

main "$@"
