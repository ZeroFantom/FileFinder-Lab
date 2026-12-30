"""Linux end-to-end checks for the Release CLI. Run from repository root."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import tempfile
import time

if not __debug__:
    raise RuntimeError("Run without -O so smoke assertions are enabled")

cli = ["dotnet", "src/Cli/bin/Release/net10.0/Cli.dll"]


def run(*args, code=0):
    p = subprocess.run([*cli, *args], capture_output=True, text=True, timeout=15)
    assert p.returncode == code, (args, p.returncode, p.stderr)
    if code:
        assert p.stderr
    return [json.loads(line) for line in p.stdout.splitlines()]


with tempfile.TemporaryDirectory() as tmp:
    free = shutil.disk_usage(tmp).free
    print(f"Space check — {free // 2**20} MiB available in temp (CLI)")
    if free < 512 * 2**20:
        raise RuntimeError("Need 512 MiB free for isolated CLI checks")
    root = Path(tmp) / "демо 1"
    sub = root / "sub"
    sub.mkdir(parents=True)
    data = {"A.txt": b"demo", "sub/copy.txt": b"demo", "sub/A.txt": b"test",
            "empty": b"", "sub/zero": b"", "single": b"1"}
    for key, value in data.items():
        (root / key).write_bytes(value)
    (sub / "loop").symlink_to(root)
    (root / "alias").symlink_to(root / "A.txt")
    (root / "broken").symlink_to(root / "missing")
    os.mkfifo(root / "pipe")
    rows = run(root)
    assert {r["Path"]: r["Bytes"] for r in rows} == {
        str(root / key): len(value) for key, value in data.items()}
    assert {r["Path"] for r in run(root, "--name", "a.TXT")} == {
        str(root / "A.txt"), str(sub / "A.txt")}
    assert not run(root, "--duplicates", "--name", "A.txt")
    assert not run(root, "--name", "absent")
    copies = run(root, "--duplicates")
    assert {r["Path"]: r["Sha256"] for r in copies} == {
        str(root / key): hashlib.sha256(data[key]).hexdigest().upper()
        for key in ["A.txt", "sub/copy.txt", "empty", "sub/zero"]}
    for args in [(), (root / "missing",), (sub / "loop",), (sub / "loop/sub",),
                 (root, "--name"), (root, "--bad"), (root / "A.txt",)]:
        assert not run(*args, code=2)
    print("CLI OK — sizes, name, hashes, empty files, links, FIFO, invalid input")

    locked = root / "locked"
    locked.mkdir()
    (locked / "hidden").write_bytes(b"demo")
    locked.chmod(0)
    try:
        if os.access(locked, os.R_OK):
            print("SKIP — elevated permissions")
        else:
            assert len(run(root, code=1)) == len(data)
            assert not run(locked, code=2)
            print("CLI OK — inaccessible folder and root")
    finally:
        locked.chmod(0o700)

    # Signal only after the process has opened a sparse fixture for hashing.
    for name in ("large1", "large2"):
        with (root / name).open("wb") as stream:
            stream.truncate(128 * 2**20)
    with subprocess.Popen([*cli, root, "--duplicates"], stdout=subprocess.PIPE,
                          stderr=subprocess.PIPE) as p:
        try:
            deadline = time.monotonic() + 10
            while time.monotonic() < deadline:
                try:
                    hashing = any(str(fd.readlink()).startswith(str(root / "large"))
                                  for fd in Path(f"/proc/{p.pid}/fd").iterdir())
                except FileNotFoundError:  # file descriptor closed between calls
                    continue
                if hashing:
                    p.send_signal(signal.SIGINT)
                    break
                time.sleep(0.005)
            out, err = p.communicate(timeout=10)
            assert p.returncode == 130 and not out, (p.returncode, err)
        finally:
            if p.poll() is None:
                p.kill()
    assert run(root, "--name", "single") == [
        {"Path": str(root / "single"), "Bytes": 1, "Sha256": None}]
    assert all((root / k).read_bytes() == v for k, v in data.items())
    print("CLI OK — SIGINT during hashing, restart, original files intact")
