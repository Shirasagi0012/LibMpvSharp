#!/usr/bin/env python3
"""Download and verify locked upstream libmpv CI artifacts into artifacts/native/."""

import argparse
import hashlib
import json
import os
import platform
import shutil
import subprocess
import sys
import urllib.request
import zipfile
from pathlib import Path
from tempfile import TemporaryDirectory

TOOLS_DIR = Path(__file__).resolve().parent
ROOT = TOOLS_DIR.parent
LOCK = json.loads((TOOLS_DIR / "libmpv.lock.json").read_text(encoding="utf-8"))


def host_rid() -> str:
    system = platform.system().lower()
    machine = platform.machine().lower()
    os_part = {"windows": "win", "linux": "linux", "darwin": "osx"}.get(system, system)
    arch_part = {"amd64": "x64", "x86_64": "x64", "arm64": "arm64", "aarch64": "arm64"}.get(machine, machine)
    return f"{os_part}-{arch_part}"


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def verify(path: Path, expected: str) -> None:
    actual = sha256(path)
    if actual != expected:
        raise ValueError(f"SHA-256 mismatch for {path.name}: expected {expected}, got {actual}")


def download(artifact_id: int, dest: Path, mirror: str | None) -> None:
    if mirror:
        req = urllib.request.Request(f"{mirror.rstrip('/')}/{artifact_id}.zip")
    else:
        token = os.environ.get("GITHUB_TOKEN") or subprocess.check_output(["gh", "auth", "token"], text=True).strip()
        req = urllib.request.Request(f"https://api.github.com/repos/{LOCK['repository']}/actions/artifacts/{artifact_id}/zip")
        req.add_unredirected_header("Authorization", f"Bearer {token}")
    with urllib.request.urlopen(req, timeout=120) as resp, dest.open("wb") as out:
        shutil.copyfileobj(resp, out)


def fetch(flavor: str, rid: str, artifact: dict, local_dir: Path | None, mirror: str | None) -> None:
    parent = ROOT / "artifacts" / "native" / flavor
    parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=parent) as tmp:
        work = Path(tmp)
        archive = (local_dir / f"{artifact['id']}.zip") if local_dir else (work / f"{artifact['id']}.zip")
        if local_dir is None:
            download(artifact["id"], archive, mirror)
        verify(archive, artifact["sha256"])

        staged = work / "staged"
        staged.mkdir()
        with zipfile.ZipFile(archive) as zf:
            headers = {name for name in zf.namelist() if name.startswith("include/mpv/") and name.endswith(".h")}
            changed = headers ^ LOCK["headers"].keys()
            if changed:
                raise ValueError(f"Public headers in {archive.name} differ from tools/libmpv.lock.json: {sorted(changed)}")
            for name, expected in (artifact["files"] | LOCK["headers"]).items():
                target = staged / name
                target.parent.mkdir(parents=True, exist_ok=True)
                with zf.open(name) as src, target.open("wb") as dst:
                    shutil.copyfileobj(src, dst)
                verify(target, expected)

        provenance = {k: LOCK[k] for k in ("repository", "commit", "runId", "version")}
        provenance.update(flavor=flavor, rid=rid, artifact=artifact)
        (staged / "provenance.json").write_text(json.dumps(provenance, indent=2) + "\n", encoding="utf-8")

        dest = parent / rid
        if dest.exists():
            shutil.rmtree(dest)
        staged.rename(dest)
    print(f"Staged {flavor} {rid} -> {dest}", flush=True)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--all", action="store_true", help="fetch all locked flavors and RIDs")
    parser.add_argument("--flavor", type=str.lower, choices=["lgpl", "gpl", "all"], default=None)
    parser.add_argument("--rid", choices=["all", *LOCK["runtimes"]], default=None)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--local-dir", type=Path, help="directory containing <artifact-id>.zip files")
    source.add_argument("--mirror-base-url", help="mirror serving <artifact-id>.zip files")
    args = parser.parse_args()

    flavor_opt = "all" if args.all and args.flavor is None else (args.flavor or "lgpl")
    rid_opt = "all" if args.all and args.rid is None else (args.rid or host_rid())

    if rid_opt != "all" and rid_opt not in LOCK["runtimes"]:
        sys.exit(f"No locked libmpv artifact for RID '{rid_opt}' (available: {', '.join(LOCK['runtimes'])}). "
                 "On Linux/macOS, install system libmpv or pass --rid explicitly.")

    flavors = ["LGPL", "GPL"] if flavor_opt == "all" else [flavor_opt.upper()]
    rids = list(LOCK["runtimes"]) if rid_opt == "all" else [rid_opt]

    for flavor in flavors:
        for rid in rids:
            fetch(flavor, rid, LOCK["runtimes"][rid][flavor], args.local_dir, args.mirror_base_url)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, zipfile.BadZipFile, subprocess.CalledProcessError) as err:
        sys.exit(str(err))
