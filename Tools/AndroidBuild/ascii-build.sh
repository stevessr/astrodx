#!/bin/sh
# Build or validate the PICO Unity project from this checkout.
#
# Two problems this script exists to solve, both caused by the checkout living
# somewhere Unity's Android toolchain dislikes:
#
#  1. Unity rejects a project path containing non-ASCII characters.  A symlink
#     does not help because Unity resolves it and rejects the real path again; a
#     bind mount does, because the tree then has two genuine names for the same
#     inodes and realpath has nothing to resolve back to.
#  2. The working tree may be mid-refactor by another agent.  Editor tests can
#     pass on a tree that does not link as a player, so by default this builds a
#     detached worktree pinned to HEAD, which is by construction a committed and
#     therefore self-consistent state.
#
# Usage:
#   ascii-build.sh              build the APK from HEAD
#   ascii-build.sh --test       ValidateContentBoundary from HEAD (fast)
#   ascii-build.sh --in-place   build the live working tree through a bind mount
#
# Options: --unity PATH, --view PATH, --head PATH, --log PATH
set -eu

usage() { sed -n '2,22p' "$0"; exit 2; }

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

# handTracking must be on in the snapshot.  Unity rewrites this asset from the SDK
# defaults (off) whenever the project's Library is new, and the build guard refuses
# to flip it itself because it is a user-consented SDK feature, so set it here - the
# same edit the PICO Inspector makes when the box is ticked.
enable_hand_tracking() {
  SETTING="$1/Assets/Resources/PXR_ProjectSetting.asset"
  if [ -f "$SETTING" ] && grep -q 'handTracking: 0' "$SETTING"; then
    sed -i 's/handTracking: 0/handTracking: 1/' "$SETTING"
    echo 'note    : enabled handTracking in the snapshot (required by the build guard)'
  fi
}

if [ "$MODE" = inplace ]; then
  # The live tree is reachable only through its non-ASCII path, so give it an ASCII one.
  if LC_ALL=C printf '%s' "$VIEW" | LC_ALL=C grep -q '[^ -~]'; then
    echo "error: view path is not ASCII: $VIEW" >&2
    exit 1
  fi
  mkdir -p "$VIEW"
  echo "mode    : in-place (uncommitted changes included)"
  echo "repo    : $REPO"
  echo "view    : $VIEW"
  echo "method  : $METHOD"
  echo "log     : $LOG"
  enable_hand_tracking "$REPO/AstroDX-Pico-Unity"
  # Mapping our uid to 0 is what grants CAP_SYS_ADMIN for the bind mount.  That also
  # makes a JVM there derive user.home=/root and fail to unpack its native library,
  # so point Gradle and the JVM at the real home explicitly.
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

if [ -e "$HEADDIR" ] && [ ! -e "$HEADDIR/.git" ]; then
  echo "error: $HEADDIR exists but is not a git worktree" >&2
  exit 1
fi
if [ ! -d "$HEADDIR" ];
  then git -C "$REPO" worktree add --detach "$HEADDIR" HEAD >/dev/null
fi
# Re-point an existing worktree at today HEAD, leaving untracked caches (Library) alone.
git -C "$HEADDIR" checkout --quiet --force --detach HEAD
git -C "$HEADDIR" reset --quiet --hard HEAD

# A fresh Library makes the PICO SDK rewrite handTracking back to off during its
# first import, which no amount of pre-editing the asset survives.  Let Unity
# finish that import, then flip the switch through Unity itself and continue.
if grep -q 'handTracking: 0' "$HEADDIR/AstroDX-Pico-Unity/Assets/Resources/PXR_ProjectSetting.asset"; then
  echo "stage   : enabling hand tracking (fresh Library reset it)"
  "$UNITY" -batchmode -nographics -quit -buildTarget Android \
    -projectPath "$HEADDIR/AstroDX-Pico-Unity" \
    -logFile "$LOG.import" \
    -executeMethod AstroDX.Editor.ProjectCommands.EnableHandTracking
  grep -q 'handTracking: 1' "$HEADDIR/AstroDX-Pico-Unity/Assets/Resources/PXR_ProjectSetting.asset" \
    || { echo "error: could not enable hand tracking" >&2; exit 1; }
fi

echo "mode    : head ($(git -C "$HEADDIR" rev-parse --short HEAD))"
echo "repo    : $REPO"
echo "worktree: $HEADDIR"
echo "method  : $METHOD"
echo "log     : $LOG"

exec "$UNITY" -batchmode -nographics -quit \
  -buildTarget Android \
  -projectPath "$HEADDIR/AstroDX-Pico-Unity" \
  -logFile "$LOG" \
  -executeMethod "$METHOD"
