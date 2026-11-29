#!/bin/sh
# Build or validate the PICO Unity project from this checkout.
#
# Two problems this script exists to solve, both caused by the checkout living
# somewhere Unity's Android toolchain dislikes:
#
#  1. Unity rejects a project path containing non-ASCII characters.  A symlink
#     does not help because Unity resolves it and rejects the real path again; a
#     bind mount does, because the tree then has two genuine ASCII-safe names
#     for the same inodes.
#  2. The working tree may be mid-refactor by another agent.  Editor tests can
#     pass on a tree that does not link as a player, so by default this builds a
#     detached worktree pinned to HEAD, which is by construction a committed and
#     therefore self-consistent state.
#
# Usage:
#   ascii-build.sh                 build the APK from HEAD
#   ascii-build.sh --test          ValidateContentBoundary from HEAD (fast)
#   ascii-build.sh --in-place      build the live working tree via a bind mount
#
# Options: --unity PATH, --view PATH, --log PATH, --head PATH
set -eu

usage() { sed -n '2,22p' "$0" ; exit 2 ; }

REPO=$(cd "$(dirname "$0")/../.." && pwd)
UNITY=${UNITY:-$(ls -d "$HOME"/Unity/Hub/Editor/*/Editor/Unity 2>/dev/null | sort -V | tail -1)}
VIEW=${VIEW:-"$HOME/astrodx-view/repo"}
HEADDIR=${HEADDIR:-"$HOME/astrodx-head"}
LOG=${LOG:-/tmp/astrodx-build.log}
METHOD=${METHOD:-AstroDX.Editor.ProjectCommands.BuildAndroid}
MODE=head

while [ $# -gt 0 ]; do
  case "$1" in
    --test)     METHOD=AstroDX.Editor.ProjectCommands.ValidateContentBoundary ; shift ;;
    --in-place) MODE=inplace ; shift ;;
    --unity)    UNITY=$2 ; shift 2 ;;
    --view)     VIEW=$2 ; shift 2 ;;
    --head)     HEADDIR=$2 ; shift 2 ;;
    --log)      LOG=$2 ; shift 2 ;;
    -h|--help)  usage ;;
    *) echo "unknown option: $1" >&2 ; usage ;;
  esac
done

if [ -z "$UNITY" ] || [ ! -x "$UNITY" ]; then
  echo "error: Unity Editor not found; set UNITY=... or pass --unity PATH" >&2
  exit 1
fi

if [ "$MODE" = inplace ]; then
  # The live tree is reachable only through its CJK path, so give it an ASCII view.
  if LC_ALL=C printf '%s' "$VIEW" | LC_ALL=C grep -q '[^ -~]'; then
    echo "error: view path is not ASCII: $VIEW" >&2
    exit 1
  fi
  mkdir -p "$VIEW"
  echo "mode    : in-place (uncommitted changes included)"
  echo "repo    : $REPO"
  echo "view    : $VIEW"
  echo "project : $VIEW/AstroDX-Pico-Unity"
  echo "method  : $METHOD"
  echo "log     : $LOG"
  # Mapping our uid to 0 is what grants CAP_SYS_ADMIN for the bind mount.  The
  # mount is private to this namespace and disappears with the process.
  # A JVM started here would derive user.home=/root, so point Gradle at the real
  # home; otherwise it cannot unpack libnative-platform.so.
  GRADLE_USER_HOME=${GRADLE_USER_HOME:-$HOME/.gradle}
  JAVA_TOOL_OPTIONS="-Duser.home=$HOME"
  export GRADLE_USER_HOME JAVA_TOOL_OPTIONS
  exec unshare --mount --map-root-user --propagation private \
    sh -c '
      set -e
      mount --bind "$1" "$2"
      shift 2
      exec "$@"
    ' sh "$REPO" "$VIEW" \
    "$UNITY" -batchmode -nographics -quit \
    -projectPath "$VIEW/AstroDX-Pico-Unity" \
    -logFile "$LOG" \
    -executeMethod "$METHOD"
fi

# HEAD mode: pin a detached worktree to HEAD so in-flight edits cannot reach the build.
if [ -e "$HEADDIR" ] && [ ! -d "$HEADDIR/.git" ] && [ ! -f "$HEADDIR/.git" ]; then
  echo "error: $HEADDIR exists but is not a git worktree" >&2
  exit 1
fi
if [ ! -d "$HEADDIR" ]; then
  git -C "$REPO" worktree add --detach "$HEADDIR" HEAD >/dev/null
fi
# Re-point an existing worktree at today's HEAD without touching untracked caches.
git -C "$HEADDIR" checkout --quiet --force --detach HEAD
git -C "$HEADDIR" reset --quiet --hard HEAD

echo "mode    : head ($(git -C "$HEADDIR" rev-parse --short HEAD))"
echo "repo    : $REPO"
echo "worktree: $HEADDIR"
echo "project : $HEADDIR/AstroDX-Pico-Unity"
echo "method  : $METHOD"
echo "log     : $LOG"

exec "$UNITY" -batchmode -nographics -quit \
  -projectPath "$HEADDIR/AstroDX-Pico-Unity" \
  -logFile "$LOG" \
  -executeMethod "$METHOD"
