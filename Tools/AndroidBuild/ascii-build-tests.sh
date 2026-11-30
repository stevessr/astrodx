#!/bin/sh
# Regression tests for Tools/AndroidBuild/ascii-build.sh.
#
# Everything runs inside a throwaway directory with a fake Unity executable, so
# no Unity installation, Android toolchain, user namespace or network is needed.
# Each test builds its own miniature git repository laid out like this checkout,
# copies ascii-build.sh into it (the script resolves REPO from its own location)
# and asserts on the snapshot worktree, the fake Unity invocation log and the
# build script's stdout/stderr.
#
# Covered cases:
#   - build without optional local cabinet content (nothing is staged)
#   - build with model + artwork + folder metas (staged, ignored, references kept)
#   - staging failure aborts before Unity is invoked
#   - an existing snapshot worktree pinned to an old commit is re-pinned
#   - refusals: --head on/inside/around the live checkout, foreign worktrees,
#     non-worktree directories, plain files and non-ASCII paths
#   - the fresh-Library hand-tracking Unity round trip (faked)
#   - -h prints usage
#
# Usage: Tools/AndroidBuild/ascii-build-tests.sh [-v]

set -u

SCRIPT_DIR=$(cd "$(dirname "$0")" && pwd)
BUILD_SCRIPT="$SCRIPT_DIR/ascii-build.sh"
if [ ! -f "$BUILD_SCRIPT" ]; then
  echo "error: $BUILD_SCRIPT not found" >&2
  exit 1
fi

VERBOSE=0
[ "${1:-}" = "-v" ] && VERBOSE=1

TMPROOT=$(mktemp -d "${TMPDIR:-/tmp}/ascii-build-tests.XXXXXX") || exit 1
trap 'rm -rf "$TMPROOT"' EXIT INT TERM

PASS=0
FAIL=0

ok()  { PASS=$((PASS + 1)); echo "ok    : $1"; }
bad() { FAIL=$((FAIL + 1)); echo "NOTOK : $1"; }
say() { [ "$VERBOSE" = 1 ] && echo "  .. $*"; return 0; }

check() {  # check <description> <predicate args...> ; predicates exit 0 on pass
  _desc=$1
  shift
  if "$@"; then
    ok "$_desc"
  else
    bad "$_desc"
  fi
}

# --- predicates ---------------------------------------------------------------
file_exists()  { [ -e "$1" ]; }
no_file()      { [ ! -e "$1" ]; }
contains()     { grep -qF -- "$2" "$1" 2>/dev/null; }
lacks()        { ! grep -qF -- "$2" "$1" 2>/dev/null; }
status_clean() { [ -z "$(git -C "$1" status --porcelain)" ]; }
head_is()      { [ "$(git -C "$1" rev-parse HEAD)" = "$2" ]; }
unity_calls()  { [ -f "$2" ] && [ "$(wc -l < "$2")" -eq "$1" ]; }

# --- fixtures -----------------------------------------------------------------

make_fake_unity() {  # make_fake_unity <testdir>
  cat > "$1/fake-unity" <<'EOF'
#!/bin/sh
printf '%s\n' "$*" >> "$FAKE_UNITY_LOG"
exit 0
EOF
  chmod +x "$1/fake-unity"
}

make_hand_tracking_unity() {  # fakes the EnableHandTracking editor round trip
  cat > "$1/fake-unity" <<'EOF'
#!/bin/sh
printf '%s\n' "$*" >> "$FAKE_UNITY_LOG"
_prev=
for _a in "$@"; do
  if [ "$_prev" = "-projectPath" ]; then _pp=$_a; fi
  _prev=$_a
done
_s="$_pp/Assets/Resources/PXR_ProjectSetting.asset"
if [ -f "$_s" ]; then
  sed -i 's/handTracking: 0/handTracking: 1/' "$_s"
fi
exit 0
EOF
  chmod +x "$1/fake-unity"
}

make_repo() {  # make_repo <dir> model|nomodel
  R=$1
  WHAT=$2
  mkdir -p "$R/Tools/AndroidBuild" "$R/AstroDX-Pico-Unity/Assets/AstroDX/Resources" \
    "$R/AstroDX-Pico-Unity/Assets/Resources"
  cp "$BUILD_SCRIPT" "$R/Tools/AndroidBuild/ascii-build.sh"
  A="$R/AstroDX-Pico-Unity/Assets/AstroDX"
  printf 'handTracking: 1\n' > "$R/AstroDX-Pico-Unity/Assets/Resources/PXR_ProjectSetting.asset"
  printf 'v1\n' > "$A/Resources/marker.txt"
  cat > "$R/.gitignore" <<'EOF'
/AstroDX-Pico-Unity/Assets/AstroDX/Resources/Cabinet/
/AstroDX-Pico-Unity/Assets/AstroDX/Resources/Cabinet.meta
/AstroDX-Pico-Unity/Assets/AstroDX/Art/Cabinet/Materials/
/AstroDX-Pico-Unity/Assets/AstroDX/Art/Cabinet/Textures/
/AstroDX-Pico-Unity/Assets/AstroDX/Art/Cabinet/Materials.meta
/AstroDX-Pico-Unity/Assets/AstroDX/Art/Cabinet/Textures.meta
EOF
  if [ "$WHAT" = model ]; then
    mkdir -p "$A/Resources/Cabinet" "$A/Art/Cabinet/Materials" "$A/Art/Cabinet/Textures"
    printf 'fake cabinet model\n' > "$A/Resources/Cabinet/DX Unity.fbx"
    {
      printf 'fileFormatVersion: 2\n'
      printf 'guid: 4cbf0dbca1ca1a5499c4b7806ab6aac5\n'
      printf 'externalObjects:\n'
      printf -- '- second: {fileID: 2100000, guid: bd65b51105667c14eacbc8662df5d711, type: 2}\n'
    } > "$A/Resources/Cabinet/DX Unity.fbx.meta"
    printf 'cabinet folder meta\n' > "$A/Resources/Cabinet.meta"
    printf 'fake texture\n' > "$A/Art/Cabinet/Textures/BodyP1Texture.png"
    printf 'guid: 9efa19daf3fd50745a0a24a744d15240\n' > "$A/Art/Cabinet/Textures/BodyP1Texture.png.meta"
    printf 'fake material\n' > "$A/Art/Cabinet/Materials/Body.mat"
    printf 'guid: bd65b51105667c14eacbc8662df5d711\n' > "$A/Art/Cabinet/Materials/Body.mat.meta"
    printf 'folder meta\n' > "$A/Art/Cabinet/Materials.meta"
    printf 'folder meta\n' > "$A/Art/Cabinet/Textures.meta"
    printf '# provenance\n' > "$A/Art/Cabinet/SOURCE.md"
    printf 'guid: 2cf460262cbd4c8ea2fbd0dc73f80878\n' > "$A/Art/Cabinet/SOURCE.md.meta"
  fi
  if [ "$WHAT" = model ]; then
    printf 'folder meta\n' > "$A/Art/Cabinet.meta"
  fi
  git -C "$R" init -q -b main 2>/dev/null || git -C "$R" init -q
  git -C "$R" add -A
  git -C "$R" -c user.name=ascii-tests -c user.email=ascii@test commit -q -m "fixture $WHAT"
}

run_build() {  # run_build <repo> <head> <testdir> [extra args...]
  _r=$1
  _h=$2
  _t=$3
  shift 3
  : > "$_t/unity.log"
  FAKE_UNITY_LOG="$_t/unity.log" sh "$_r/Tools/AndroidBuild/ascii-build.sh" \
    --unity "$_t/fake-unity" --head "$_h" --log "$_t/build.log" "$@" \
    > "$_t/out" 2> "$_t/err"
  RC=$?
}

# --- tests --------------------------------------------------------------------

t_no_model() {
  say "no-model"
  T="$TMPROOT/no-model"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  make_fake_unity "$T"
  run_build "$T/repo" "$T/snap" "$T"
  check "no-model: build succeeds"                      test "$RC" -eq 0
  check "no-model: Unity invoked exactly once"          unity_calls 1 "$T/unity.log"
  check "no-model: targets Android"                     contains "$T/unity.log" "-buildTarget Android"
  check "no-model: builds the snapshot project"         contains "$T/unity.log" "-projectPath $T/snap/AstroDX-Pico-Unity"
  check "no-model: nothing staged"                      no_file "$T/snap/AstroDX-Pico-Unity/Assets/AstroDX/Resources/Cabinet"
  check "no-model: no stage messages"                   lacks "$T/out" "stage   :"
  check "no-model: snapshot reports the pinned commit"  contains "$T/out" "mode    : head ($(git -C "$T/repo" rev-parse --short HEAD))"
  check "no-model: snapshot worktree is registered"     head_is "$T/snap" "$(git -C "$T/repo" rev-parse HEAD)"
}

t_with_model() {
  say "with-model"
  T="$TMPROOT/with-model"; mkdir -p "$T"
  make_repo "$T/repo" model
  make_fake_unity "$T"
  run_build "$T/repo" "$T/snap" "$T"
  D="$T/snap/AstroDX-Pico-Unity/Assets/AstroDX"
  check "with-model: build succeeds"                    test "$RC" -eq 0
  check "with-model: Unity invoked exactly once"        unity_calls 1 "$T/unity.log"
  check "with-model: model staged"                      file_exists "$D/Resources/Cabinet/DX Unity.fbx"
  check "with-model: model meta staged"                 file_exists "$D/Resources/Cabinet/DX Unity.fbx.meta"
  check "with-model: folder meta staged"                file_exists "$D/Resources/Cabinet.meta"
  check "with-model: texture staged"                    file_exists "$D/Art/Cabinet/Textures/BodyP1Texture.png"
  check "with-model: texture meta staged"               file_exists "$D/Art/Cabinet/Textures/BodyP1Texture.png.meta"
  check "with-model: material staged"                   file_exists "$D/Art/Cabinet/Materials/Body.mat"
  check "with-model: material meta staged"              file_exists "$D/Art/Cabinet/Materials/Body.mat.meta"
  check "with-model: Materials.meta staged"             file_exists "$D/Art/Cabinet/Materials.meta"
  check "with-model: Textures.meta staged"              file_exists "$D/Art/Cabinet/Textures.meta"
  check "with-model: fbx reference resolves to staged material guid" \
        contains "$D/Art/Cabinet/Materials/Body.mat.meta" "guid: bd65b51105667c14eacbc8662df5d711"
  check "with-model: tracked SOURCE.md survives"        contains "$D/Art/Cabinet/SOURCE.md" "# provenance"
  check "with-model: stage messages printed"            contains "$T/out" "stage   : local cabinet model"
  check "with-model: artwork stage message printed"     contains "$T/out" "stage   : local cabinet artwork"
  check "with-model: folder meta stage message printed" contains "$T/out" "stage   : local Resources/Cabinet.meta"
  check "with-model: snapshot git status unchanged"     status_clean "$T/snap"
  check "with-model: build log holds one Unity run"     unity_calls 1 "$T/unity.log"
}

t_stage_failure() {
  say "stage-failure"
  if [ "$(id -u)" = "0" ]; then
    echo "skip  : stage-failure (running as root bypasses file permissions)"
    return 0
  fi
  T="$TMPROOT/stage-failure"; mkdir -p "$T"
  make_repo "$T/repo" model
  make_fake_unity "$T"
  F="$T/repo/AstroDX-Pico-Unity/Assets/AstroDX/Resources/Cabinet/DX Unity.fbx"
  chmod 000 "$F"
  run_build "$T/repo" "$T/snap" "$T"
  chmod 644 "$F"
  check "stage-failure: build aborts"                    test "$RC" -ne 0
  check "stage-failure: error explains staging"          contains "$T/err" "could not stage the local cabinet model"
  check "stage-failure: Unity never invoked"             unity_calls 0 "$T/unity.log"
  check "stage-failure: no model staged into snapshot"   no_file "$T/snap/AstroDX-Pico-Unity/Assets/AstroDX/Resources/Cabinet/DX Unity.fbx"
  check "stage-failure: hand-tracking Unity not started" no_file "$T/build.log.import"
}

t_repin_old_snapshot() {
  say "repin-old-snapshot"
  T="$TMPROOT/repin"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  C1=$(git -C "$T/repo" rev-parse HEAD)
  git -C "$T/repo" worktree add --detach "$T/snap" "$C1" > /dev/null 2>&1
  # Advance the source repository after the snapshot was pinned.
  printf 'v2\n' > "$T/repo/AstroDX-Pico-Unity/Assets/AstroDX/Resources/marker.txt"
  git -C "$T/repo" add -A
  git -C "$T/repo" -c user.name=ascii-tests -c user.email=ascii@test commit -q -m "second commit"
  C2=$(git -C "$T/repo" rev-parse HEAD)
  [ "$C1" != "$C2" ] || { bad "repin: fixture must produce two distinct commits"; return 0; }
  check "repin: snapshot starts at the old commit"       head_is "$T/snap" "$C1"
  make_fake_unity "$T"
  run_build "$T/repo" "$T/snap" "$T"
  check "repin: build succeeds"                          test "$RC" -eq 0
  check "repin: snapshot re-pinned to current HEAD"      head_is "$T/snap" "$C2"
  check "repin: snapshot content follows the new commit" contains "$T/snap/AstroDX-Pico-Unity/Assets/AstroDX/Resources/marker.txt" "v2"
  check "repin: Unity built the refreshed snapshot"      contains "$T/unity.log" "-projectPath $T/snap/AstroDX-Pico-Unity"
}

t_hand_tracking_round_trip() {
  say "hand-tracking"
  T="$TMPROOT/handtracking"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  printf 'handTracking: 0\n' > "$T/repo/AstroDX-Pico-Unity/Assets/Resources/PXR_ProjectSetting.asset"
  git -C "$T/repo" add -A
  git -C "$T/repo" -c user.name=ascii-tests -c user.email=ascii@test commit -q -m "handTracking off"
  make_hand_tracking_unity "$T"
  run_build "$T/repo" "$T/snap" "$T"
  S="$T/snap/AstroDX-Pico-Unity/Assets/Resources/PXR_ProjectSetting.asset"
  check "hand-tracking: build succeeds"                  test "$RC" -eq 0
  check "hand-tracking: Unity ran twice (consent + build)" unity_calls 2 "$T/unity.log"
  check "hand-tracking: consent run used EnableHandTracking" contains "$T/unity.log" "-executeMethod AstroDX.Editor.ProjectCommands.EnableHandTracking"
  check "hand-tracking: consent log went to .import"     contains "$T/unity.log" "build.log.import"
  check "hand-tracking: asset flipped on in the snapshot" contains "$S" "handTracking: 1"
  check "hand-tracking: consent message printed"         contains "$T/out" "enabling hand tracking"
}

t_refuse_live_checkout() {
  say "refuse-live-checkout"
  T="$TMPROOT/refuse-live"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  make_fake_unity "$T"
  run_build "$T/repo" "$T/repo" "$T"
  check "refuse-live: build aborts"                      test "$RC" -ne 0
  check "refuse-live: explains the refusal"              contains "$T/err" "it is the live checkout or inside it"
  check "refuse-live: Unity never invoked"               unity_calls 0 "$T/unity.log"
  check "refuse-live: tracked asset untouched"           contains "$T/repo/AstroDX-Pico-Unity/Assets/Resources/PXR_ProjectSetting.asset" "handTracking: 1"
  check "refuse-live: repository status unchanged"       status_clean "$T/repo"
}

t_refuse_inside_repo() {
  say "refuse-inside-repo"
  T="$TMPROOT/refuse-inside"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  make_fake_unity "$T"
  run_build "$T/repo" "$T/repo/AstroDX-Pico-Unity" "$T"
  check "refuse-inside: build aborts"                    test "$RC" -ne 0
  check "refuse-inside: explains the refusal"            contains "$T/err" "it is the live checkout or inside it"
  check "refuse-inside: Unity never invoked"             unity_calls 0 "$T/unity.log"
  check "refuse-inside: repository status unchanged"     status_clean "$T/repo"
}

t_refuse_contains_repo() {
  say "refuse-contains-repo"
  T="$TMPROOT/refuse-contains"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  make_fake_unity "$T"
  run_build "$T/repo" "$T" "$T"
  check "refuse-contains: build aborts"                  test "$RC" -ne 0
  check "refuse-contains: explains the refusal"          contains "$T/err" "the live checkout is inside it"
  check "refuse-contains: Unity never invoked"           unity_calls 0 "$T/unity.log"
  check "refuse-contains: repository status unchanged"   status_clean "$T/repo"
}

t_refuse_foreign_worktree() {
  say "refuse-foreign-worktree"
  T="$TMPROOT/refuse-foreign"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  make_repo "$T/other" nomodel
  git -C "$T/other" worktree add --detach "$T/foreign" HEAD > /dev/null 2>&1
  FC=$(git -C "$T/foreign" rev-parse HEAD)
  make_fake_unity "$T"
  run_build "$T/repo" "$T/foreign" "$T"
  check "refuse-foreign: build aborts"                   test "$RC" -ne 0
  check "refuse-foreign: explains the refusal"           contains "$T/err" "worktree of another repository"
  check "refuse-foreign: Unity never invoked"            unity_calls 0 "$T/unity.log"
  check "refuse-foreign: foreign snapshot untouched"     head_is "$T/foreign" "$FC"
  check "refuse-foreign: foreign snapshot status clean"  status_clean "$T/foreign"
}

t_refuse_non_worktree() {
  say "refuse-non-worktree"
  T="$TMPROOT/refuse-plain"; mkdir -p "$T/plain"
  make_repo "$T/repo" nomodel
  make_fake_unity "$T"
  printf 'keep me\n' > "$T/plain/keepme"
  run_build "$T/repo" "$T/plain" "$T"
  check "refuse-plain: build aborts"                     test "$RC" -ne 0
  check "refuse-plain: explains the refusal"             contains "$T/err" "not a git worktree"
  check "refuse-plain: Unity never invoked"              unity_calls 0 "$T/unity.log"
  check "refuse-plain: directory content preserved"      contains "$T/plain/keepme" "keep me"
}

t_refuse_file_head() {
  say "refuse-file-head"
  T="$TMPROOT/refuse-file"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  make_fake_unity "$T"
  printf 'x\n' > "$T/afile"
  run_build "$T/repo" "$T/afile" "$T"
  check "refuse-file: build aborts"                      test "$RC" -ne 0
  check "refuse-file: explains the refusal"              contains "$T/err" "not a directory"
  check "refuse-file: Unity never invoked"               unity_calls 0 "$T/unity.log"
}

t_refuse_non_ascii() {
  say "refuse-non-ascii"
  T="$TMPROOT/refuse-ascii"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  make_fake_unity "$T"
  run_build "$T/repo" "$T/中文head" "$T"
  check "refuse-ascii: build aborts"                     test "$RC" -ne 0
  check "refuse-ascii: explains the refusal"             contains "$T/err" "head path is not ASCII"
  check "refuse-ascii: Unity never invoked"              unity_calls 0 "$T/unity.log"
  check "refuse-ascii: no snapshot was created"          no_file "$T/中文head"
}

t_usage() {
  say "usage"
  T="$TMPROOT/usage"; mkdir -p "$T"
  make_repo "$T/repo" nomodel
  make_fake_unity "$T"
  run_build "$T/repo" "$T/snap" "$T" -h
  check "usage: -h exits with 2"                         test "$RC" -eq 2
  check "usage: prints the header"                       contains "$T/out" "Build or validate the PICO Unity project"
  check "usage: Unity never invoked"                     unity_calls 0 "$T/unity.log"
}

t_no_model
t_with_model
t_stage_failure
t_repin_old_snapshot
t_hand_tracking_round_trip
t_refuse_live_checkout
t_refuse_inside_repo
t_refuse_contains_repo
t_refuse_foreign_worktree
t_refuse_non_worktree
t_refuse_file_head
t_refuse_non_ascii
t_usage

echo
echo "passed : $PASS"
echo "failed : $FAIL"
if [ "$FAIL" -ne 0 ]; then
  echo "Some tests failed; re-run with -v for fixture progress."
  exit 1
fi
