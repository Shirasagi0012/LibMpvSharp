#!/usr/bin/env python3
"""Fetch the locked upstream libmpv artifacts and pack their runtime NuGets."""

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import urllib.request
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path
from tempfile import TemporaryDirectory


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ARTIFACTS = ROOT / "artifacts"
LOCK = json.loads((HERE / "native.lock.json").read_text(encoding="utf-8"))
UPSTREAM = f"https://github.com/{LOCK['repository']}"


def verify(path: Path, expected: str) -> None:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    if digest.hexdigest() != expected:
        raise ValueError(f"SHA-256 mismatch for {path.name}: expected {expected}, got {digest.hexdigest()}")


def write_provenance(directory: Path, flavor: str, runtimes: dict) -> None:
    data = {key: LOCK[key] for key in ("repository", "commit", "runId")}
    data.update(flavor=flavor, runtimes=runtimes)
    (directory / "provenance.json").write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")


def download(artifact_id: int, archive: Path, mirror: str | None) -> None:
    if mirror:
        request = urllib.request.Request(f"{mirror.rstrip('/')}/{artifact_id}.zip")
    else:
        token = os.environ.get("GITHUB_TOKEN") or subprocess.check_output(["gh", "auth", "token"], text=True).strip()
        request = urllib.request.Request(f"https://api.github.com/repos/{LOCK['repository']}/actions/artifacts/{artifact_id}/zip")
        # The API redirects to a signed storage URL that needs no credentials.
        request.add_unredirected_header("Authorization", f"Bearer {token}")
    with urllib.request.urlopen(request, timeout=120) as response, archive.open("wb") as target:
        shutil.copyfileobj(response, target)


def fetch(args, flavor: str, rid: str, artifact: dict) -> None:
    parent = ARTIFACTS / "native" / flavor
    parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=parent) as temporary:
        work = Path(temporary)
        archive = (args.local_dir or work) / f"{artifact['id']}.zip"
        if args.local_dir is None:
            download(artifact["id"], archive, args.mirror_base_url)
        verify(archive, artifact["sha256"])

        staged = work / "new"
        staged.mkdir()
        with zipfile.ZipFile(archive) as package:
            for name, digest in artifact["files"].items():
                with package.open(name) as source, (staged / name).open("wb") as target:
                    shutil.copyfileobj(source, target)
                verify(staged / name, digest)
        write_provenance(staged, flavor, {rid: artifact})
        notice = (HERE / "NOTICE.txt").read_text(encoding="utf-8")
        (staged / "NOTICE.txt").write_text(notice.format(flavor=flavor, upstream=UPSTREAM, **LOCK), encoding="utf-8")

        destination = parent / rid
        backup = work / "previous"
        if destination.exists():
            destination.rename(backup)
        try:
            staged.rename(destination)
        except OSError:
            if backup.exists():
                backup.rename(destination)
            raise
    print(f"Verified and staged {flavor} {rid} in {destination}", flush=True)


def pack(args, flavor: str, rid: str | None, runtimes: dict) -> None:
    package_id = f"LibMpvSharp.Native.{flavor}"
    template = "meta"
    if rid:
        package_id += f".{rid}"
        template = "runtime"
    spec = ET.parse(HERE / f"{template}.nuspec")
    with TemporaryDirectory() as temporary:
        work = Path(temporary)
        stage = ARTIFACTS / "native" / flavor / (rid or next(iter(runtimes)))
        if rid:
            for name, digest in runtimes[rid]["files"].items():
                verify(stage / name, digest)
                if name != f"LICENSE.{flavor}":
                    ET.SubElement(spec.find("files"), "file", src=str(stage / name), target=f"runtimes/{rid}/native")
            provenance = stage / "provenance.json"
        else:
            for runtime in runtimes:
                ET.SubElement(spec.find("metadata/dependencies"), "dependency", id=f"{package_id}.{runtime}", version="[$version$]")
            write_provenance(work, flavor, runtimes)
            provenance = work / "provenance.json"

        props = dict(id=package_id, version=args.version, flavor=flavor, commit=LOCK["commit"],
                     stage=stage, provenance=provenance, guard=HERE / "NativeFlavor.targets", licenses=HERE / "licenses")
        nuspec = work / f"{package_id}.nuspec"
        spec.write(nuspec, encoding="utf-8", xml_declaration=True)
        subprocess.run(["dotnet", "pack", str(nuspec), "--output", str(args.output.resolve()),
                        *(f"--property:{key}={value}" for key, value in props.items())], cwd=ROOT, check=True)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    fetcher = commands.add_parser("fetch", help="verify archives and stage the runtime files")
    source = fetcher.add_mutually_exclusive_group()
    source.add_argument("--local-dir", type=Path, help="directory containing <artifact-id>.zip files")
    source.add_argument("--mirror-base-url", help="mirror serving <artifact-id>.zip files")
    packer = commands.add_parser("pack", help="pack staged runtimes and, with --rid all, their meta-packages")
    packer.add_argument("--version", default=LOCK["version"], help="override the native NuGet version")
    packer.add_argument("--output", type=Path, default=ARTIFACTS / "packages")
    for command in (fetcher, packer):
        command.add_argument("--flavor", type=str.lower, choices=["all", "lgpl", "gpl"], default="all")
        command.add_argument("--rid", choices=["all", *LOCK["runtimes"]], default="all")
    args = parser.parse_args()
    for flavor in (["LGPL", "GPL"] if args.flavor == "all" else [args.flavor.upper()]):
        runtimes = {rid: variants[flavor] for rid, variants in LOCK["runtimes"].items()}
        for rid in (runtimes if args.rid == "all" else [args.rid]):
            if args.command == "fetch":
                fetch(args, flavor, rid, runtimes[rid])
            else:
                pack(args, flavor, rid, runtimes)
        if args.command == "pack" and args.rid == "all":
            pack(args, flavor, None, runtimes)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, zipfile.BadZipFile, subprocess.CalledProcessError) as error:
        sys.exit(str(error))
