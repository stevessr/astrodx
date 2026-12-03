#!/usr/bin/env python3
"""Send one allowlisted command to a running AstroDX Android development build."""
import argparse
import subprocess
import time
import uuid

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--serial", required=True)
parser.add_argument("--adb-port", type=int, default=5037)
parser.add_argument("command", choices=["state", "frames", *(f"settings-{i}" for i in range(5))])
args = parser.parse_args()
adb = ["adb", "-P", str(args.adb_port), "-s", args.serial]
package = "com.astrodx.pico"
token = uuid.uuid4().hex
subprocess.run(
    [*adb, "shell", "-T", f"run-as {package} sh -c 'cat > files/astrodx-debug.tmp && mv files/astrodx-debug.tmp files/astrodx-debug.request'"],
    input=f"{token} {args.command}\n", text=True, check=True, timeout=8,
)
deadline = time.monotonic() + 12
while time.monotonic() < deadline:
    log = subprocess.check_output([*adb, "logcat", "-d", "-s", "Unity:I"], text=True, timeout=8)
    for line in log.splitlines():
        marker = f"[AstroDX.Debug] {token} "
        if marker in line:
            response = line.split(marker, 1)[1]
            print(response)
            raise SystemExit(0 if response.startswith("ok ") else 1)
    time.sleep(0.35)
raise SystemExit("No reply: confirm the development build is foregrounded and initialized.")
