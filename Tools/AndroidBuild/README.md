# Building the Android APK from this checkout

`ascii-build.sh` builds (or validates) the PICO project without copying it to a
second location.

## Why it exists

Unity's Android tools reject a project path that contains non-ASCII characters:

```
UnityException: Invalid project path
Project path '.../文档/.../AstroDX-Pico-Unity' contains non-ASCII characters at
position 12, Android Tools don't work properly with non-ASCII paths. Please move
your project to path containing only ASCII characters.
```

This repository lives under a directory whose name is CJK, so an Android player
build fails before it starts. Editor work (Play mode, EditMode tests) is not
affected - only the Android toolchain is.

A symlink to an ASCII path does **not** work: Unity resolves it and checks the
real path again, so the CJK directory is rediscovered.

A bind mount does work. The project becomes genuinely reachable through an
all-ASCII directory while every file keeps its identity, so `realpath` has
nothing to resolve back to:

```
inode 55428535  .../文档/.../AstroDX-Pico-Unity/Assets/AstroDX/Runtime/AstroDXApp.cs
inode 55428535  ~/astrodx-view/repo/AstroDX-Pico-Unity/Assets/AstroDX/Runtime/AstroDXApp.cs
```

There is no second copy, so nothing can drift out of sync and no multi-gigabyte
`Library/` has to be duplicated. The script keeps the mount inside a private
mount namespace owned by the build process, so it needs no `sudo`, does not
touch `/etc/fstab`, and disappears when the build exits.

## Usage

```sh
./Tools/AndroidBuild/ascii-build.sh            # build Builds/Android/AstroDX-Pico.apk
./Tools/AndroidBuild/ascii-build.sh --test     # ValidateContentBoundary only (fast)
```

Options: `--unity PATH`, `--view PATH`, `--log PATH`, `-h`.

Both paths can be overridden with the `UNITY` / `VIEW` / `LOG` environment
variables. `UNITY` is auto-detected from `~/Unity/Hub/Editor/*/Editor/Unity`.

## The repository root is what gets mounted

The script mounts the repository root, not `AstroDX-Pico-Unity/`, because the
build guard looks for the reviewed debug bundle as a sibling of the project:

```
<repo>/DebugContent/AstroDX-Debug-CC0.adx
<repo>/AstroDX-Pico-Unity/
```

Mounting only the project directory makes the guard fail with
"Missing or modified reviewed CC0 debug bundle".

## Requirement

Unprivileged user namespaces must be usable, which is what
`unshare --map-root-user` needs:

```sh
unshare -rm true && echo ok
```

If that fails, the mount cannot be made without root and the only alternative is
moving the checkout itself to an ASCII path.

## Gradle inside the namespace

`unshare --map-root-user` presents our user as uid 0, which is what buys the
`CAP_SYS_ADMIN` needed for `mount --bind`. The side effect is that a JVM started
inside the namespace derives `user.home=/root` from `getpwuid` and tries to unpack
its native library into `/root/.gradle`. `/root` belongs to the real root account,
so that write fails and the build dies in Gradle with:

```
Could not initialize native services.
  > Failed to load native library 'libnative-platform.so' for Linux amd64.
```

Nothing in that message mentions paths, which is why it reads like a broken Gradle
install. The script exports `GRADLE_USER_HOME` and `-Duser.home` pointing at the
real home, which also lets Gradle reuse the native library already unpacked there
by ordinary non-namespace builds.
