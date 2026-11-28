#!/bin/sh
set -eu

if [ "$#" -gt 1 ]; then
    printf 'Usage: %s [PLAYER_EXECUTABLE]\n' "$0" >&2
    exit 2
fi

if command -v xdg-mime >/dev/null 2>&1; then
    registrar=xdg-mime
elif command -v gio >/dev/null 2>&1; then
    registrar=gio
else
    printf 'Install xdg-mime or gio to register the desktop protocol.\n' >&2
    exit 1
fi

source_dir=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)
case "${XDG_DATA_HOME:-}" in
    /*) data_dir=$XDG_DATA_HOME ;;
    *) data_dir="$HOME/.local/share" ;;
esac
helper="$data_dir/astrodx-online-import/astrodx-online-import"
desktop_id=astrodx-online-import.desktop
applications="$data_dir/applications"
mime=x-scheme-handler/astrodx-import

python3 - "$source_dir" "$helper" "$applications/$desktop_id" "$@" <<'PY'
import os
from pathlib import Path
from shutil import copyfile
import sys

source, helper, desktop = map(Path, sys.argv[1:4])


def desktop_argument(path):
    value = str(path)
    if any(character in value for character in "\r\n\t"):
        raise SystemExit("Desktop launcher paths cannot contain tabs or line breaks.")
    # Exec has its own escaping rules on top of the Desktop Entry string escaping.
    escaped = value.replace("%", "%%")
    for character in ('\\', '"', '`', '$'):
        escaped = escaped.replace(character, "\\" + character)
    return '"' + escaped.replace("\\", "\\\\") + '"'


command = f"/usr/bin/env {desktop_argument(helper)}"
if len(sys.argv) == 5:
    player = Path(sys.argv[4]).expanduser().resolve()
    if not player.is_file() or not os.access(player, os.X_OK):
        raise SystemExit(f"Player path is not an executable file: {player}")
    command += f" --player {desktop_argument(player)}"

entry = (source / desktop.name).read_text(encoding="utf-8")
entry = entry.replace("Exec=astrodx-online-import", f"Exec={command}", 1)
helper.parent.mkdir(parents=True, exist_ok=True)
copyfile(source / helper.name, helper)
helper.chmod(0o755)
desktop.parent.mkdir(parents=True, exist_ok=True)
desktop.write_text(entry, encoding="utf-8")
PY

if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$applications"
fi
if [ "$registrar" = xdg-mime ]; then
    xdg-mime default "$desktop_id" "$mime"
else
    gio mime "$mime" "$desktop_id"
fi
printf 'Registered %s with %s\n' "$mime" "$desktop_id"
