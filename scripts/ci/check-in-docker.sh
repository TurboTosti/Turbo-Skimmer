#!/usr/bin/env bash
# Runs the check the way Agent Manager runs it: scripts/ci/check.sh in the check image,
# as user 1000, in /work, on a fresh copy of the source (no .git, bin, obj), WITHOUT network.
#
#   bash scripts/ci/check-in-docker.sh
#
# Needs Docker. Builds the image from docker/check.Dockerfile first (tag turboskimmer-check:local,
# or the tag in CHECK_IMAGE). The build context is an empty folder, so the image cannot copy source.
# Works in Git Bash on Windows and in bash on Linux.
set -euo pipefail

readonly IMAGE="${CHECK_IMAGE:-turboskimmer-check:local}"
TEMP_DIR=""

step() {
    printf '\n==> %s\n' "$*"
}

run() {
    printf '+ %s\n' "$*"
    "$@"
}

is_windows() {
    case "$(uname -s)" in
        MINGW* | MSYS* | CYGWIN*) return 0 ;;
        *) return 1 ;;
    esac
}

# Prints a folder path in the form docker.exe understands (C:/... in Git Bash).
host_path() {
    if is_windows; then
        (cd "$1" && pwd -W)
    else
        (cd "$1" && pwd)
    fi
}

main() {
    local repo_root temp
    repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
    temp="$(mktemp -d "${TMPDIR:-/tmp}/turboskimmer-check.XXXXXX")"
    # Global, because the EXIT trap runs after main has returned.
    TEMP_DIR="${temp}"
    trap 'rm -rf "${TEMP_DIR}"' EXIT
    mkdir -p "${temp}/context" "${temp}/work"

    # Git Bash rewrites arguments that look like POSIX paths (for example /work). Docker needs them as they are.
    export MSYS_NO_PATHCONV=1

    step "Build image ${IMAGE}"
    run docker build --file "$(host_path "${repo_root}/docker")/check.Dockerfile" --tag "${IMAGE}" \
        "$(host_path "${temp}/context")"

    step "Copy the source to ${temp}/work (without .git, bin, obj)"
    tar -C "${repo_root}" \
        --exclude=./.git --exclude=bin --exclude=obj --exclude=./TestResults --exclude=./release-artifacts \
        --exclude=./.vs --exclude=./.agent_bridge --exclude=./.manager \
        -cf - . | tar -C "${temp}/work" -xf -
    # User 1000 must be able to write bin/ and obj/ in the copy.
    chmod -R a+rwX "${temp}/work"

    step "Run scripts/ci/check.sh in the image (no network, user 1000)"
    run docker run --rm --network none --user 1000:1000 \
        --volume "$(host_path "${temp}/work"):/work" --workdir /work \
        "${IMAGE}" bash scripts/ci/check.sh
}

main "$@"
