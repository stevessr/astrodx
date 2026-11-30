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
#     detached snapshot worktree pinned to the source repository's current HEAD
#     commit, which is by construction a committed and self-consistent state.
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
MODE="head"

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

# The cabinet model and its artwork are optional local content: .gitignore keeps
# them out of the repository, so a worktree checked out from HEAD never contains
# them and a build from that snapshot ships without the machine - the playfield
# renders as a bare ring. Stage whatever the live tree has before building; the
# staged files stay ignored in the snapshot, so its git status does not change.
# Any staging failure aborts the build before Unity is started.
stage_local_art() {
  SRC="$REPO/AstroDX-Pico-Unity/Assets/AstroDX"
  DST="$1/AstroDX-Pico-Unity/Assets/AstroDX"
  if [ -d "$SRC/Resources/Cabinet" ]; then
    mkdir -p "$DST/Resources/Cabinet" \
      || { echo "error: cannot create $DST/Resources/Cabinet" >&2; exit 1; }
    cp -R "$SRC/Resources/Cabinet/." "$DST/Resources/Cabinet/" \
      || { echo "error: could not stage the local cabinet model into the snapshot" >&2; exit 1; }
    echo "stage   : local cabinet model"
    # The folder meta lives beside the directory, not inside it.  Copy it so the
    # snapshot keeps the same folder GUID as the live tree; without it Unity mints
    # a fresh GUID, which is harmless but makes Library caches differ.
    if [ -f "$SRC/Resources/Cabinet.meta" ]; then
      cp "$SRC/Resources/Cabinet.meta" "$DST/Resources/Cabinet.meta" \
        || { echo "error: could not stage Resources/Cabinet.meta" >&2; exit 1; }
      echo "stage   : local Resources/Cabinet.meta"
    fi
  fi
  if [ -d "$SRC/Art/Cabinet" ]; then
    mkdir -p "$DST/Art/Cabinet" \
      || { echo "error: cannot create $DST/Art/Cabinet" >&2; exit 1; }
    cp -R "$SRC/Art/Cabinet/." "$DST/Art/Cabinet/" \
      || { echo "error: could not stage the local cabinet artwork into the snapshot" >&2; exit 1; }
    echo "stage   : local cabinet artwork"
  fi
}

# Resolve a checkout's shared .git directory as an absolute, symlink-free path.
resolve_git_dir() {
  G=$(git -C "$1" rev-parse --git-common-dir) || return 1
  case "$G" in
    /*) ;;
    *) G="$1/$G" ;;
  esac
  cd "$G" 2>/dev/null && pwd -P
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

# The snapshot is pinned to the source repository's HEAD at build start, and the
# commit is named explicitly.  Re-running a bare `checkout HEAD` inside the
# worktree would re-resolve the worktree's own HEAD, which never moves by
# itself, so a reused snapshot would keep silently rebuilding an old commit (an
# earlier ~/astrodx-head2 sat a day behind main because of exactly this).
PIN=$(git -C "$REPO" rev-parse HEAD) \
  || { echo "error: cannot resolve the source repository HEAD in $REPO" >&2; exit 1; }

# Unity's Android toolchain needs an ASCII snapshot path, like the view path.
case "$HEADDIR" in
  /*) ;;
  *) HEADDIR="$PWD/$HEADDIR" ;;
esac
if LC_ALL=C printf '%s' "$HEADDIR" | LC_ALL=C grep -q '[^ -~]'; then
  echo "error: head path is not ASCII: $HEADDIR" >&2
  exit 1
fi

# Worktree safety: reset --hard is destructive, so only ever point it at a
# snapshot worktree outside the live checkout that belongs to this repository.
# Containment is checked first so an accidental --head into the live checkout
# reports the precise refusal instead of a generic worktree-shape error.
if [ -e "$HEADDIR" ] && [ ! -d "$HEADDIR" ]; then
  echo "error: $HEADDIR exists but is not a directory" >&2
  exit 1
fi
REPO_REAL=$(cd "$REPO" && pwd -P)
if [ -d "$HEADDIR" ]; then
  HEAD_REAL=$(cd "$HEADDIR" && pwd -P)
else
  HEAD_PARENT=$(dirname "$HEADDIR")
  HEAD_REAL=$(cd "$HEAD_PARENT" 2>/dev/null && pwd -P) || HEAD_REAL=$HEAD_PARENT
  HEAD_REAL="$HEAD_REAL/$(basename "$HEADDIR")"
fi
case "$HEAD_REAL" in
  "$REPO_REAL"|"$REPO_REAL"/*)
    echo "error: refusing --head $HEADDIR: it is the live checkout or inside it" >&2
    exit 1 ;;
esac
case "$REPO_REAL" in
  "$HEAD_REAL"|"$HEAD_REAL"/*)
    echo "error: refusing --head $HEADDIR: the live checkout is inside it" >&2
    exit 1 ;;
esac
if [ -e "$HEADDIR" ] && [ ! -e "$HEADDIR/.git" ]; then
  echo "error: $HEADDIR exists but is not a git worktree" >&2
  exit 1
fi
if [ -e "$HEADDIR/.git" ]; then
  REPO_GIT=$(resolve_git_dir "$REPO") \
    || { echo "error: $REPO is not a usable git repository" >&2; exit 1; }
  HEAD_GIT=$(resolve_git_dir "$HEADDIR") \
    || { echo "error: $HEADDIR is not a usable git worktree" >&2; exit 1; }
  if [ "$REPO_GIT" != "$HEAD_GIT" ]; then
    echo "error: $HEADDIR is a worktree of another repository ($HEAD_GIT)" >&2
    echo "       remove it or pass a different --head location" >&2
    exit 1
  fi
fi

if [ ! -d "$HEADDIR" ]; then
  git -C "$REPO" worktree add --detach "$HEADDIR" "$PIN" >/dev/null \
    || { echo "error: could not create the snapshot worktree at $HEADDIR" >&2
         echo "       (git worktree prune clears stale registrations)" >&2
         exit 1; }
fi
# Re-pin an existing snapshot to the source repository's current commit, keeping
# untracked caches (Library) and previously staged local content in place.
git -C "$HEADDIR" checkout --quiet --force --detach "$PIN" \
  || { echo "error: could not re-pin the snapshot worktree to $PIN" >&2; exit 1; }
git -C "$HEADDIR" reset --quiet --hard "$PIN"

# HEAD is tracked content only; the optional cabinet model lives outside git.
# Stage it before any Unity run so a staging failure cannot waste an import.
stage_local_art "$HEADDIR"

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
