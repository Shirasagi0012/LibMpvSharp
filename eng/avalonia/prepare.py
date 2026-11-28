"""Build the pinned desktop Avalonia HDR packages into the local restore feed."""

import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[2]
COMMIT = "a3417cae7c8fcb1823a040ce227fcfcd7edb0522"
VERSION = ET.parse(ROOT / "Directory.Build.props").findtext(".//AvaloniaHdrVersion")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", help="Avalonia HDR Git checkout or repository URL containing the pinned commit")
    args = parser.parse_args()
    local = Path(args.source).resolve()
    feed = ROOT / "artifacts" / "avalonia-hdr"
    feed.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="avalonia-hdr-") as work:
        def run(*command, env=None):
            subprocess.run(command, cwd=work, check=True, env=env)

        run("git", "init", "-q")
        run("git", "remote", "add", "origin", str(local) if local.is_dir() else args.source)
        run("git", "fetch", "--depth=1", "origin", COMMIT)
        run("git", "checkout", "--detach", "--quiet", "FETCH_HEAD")
        git = ["git"]
        for name in ("XamlX", "Avalonia.DBus"):
            checkout = local / "external" / name
            if (checkout / ".git").exists():
                git.extend(["-c", "protocol.file.allow=always", "-c", f"submodule.{name}.url={checkout}"])
        run(*git, "submodule", "update", "--init")

        # Limit the fork's traversal to desktop packages in this private checkout.
        traversal = Path(work) / "dirs.proj"
        project = ET.parse(traversal)
        group = ET.SubElement(project.getroot(), "ItemGroup")
        ET.SubElement(group, "ProjectReference", Remove=";".join(
            f"src/{path}/**/*.*proj" for path in ("Android", "Browser", "iOS", "Windows/Avalonia.WinUI")))
        project.write(traversal, encoding="utf-8")
        env = dict(os.environ, ForcePackAvaloniaNative="True", SkipObscurePlatforms="True",
                   SkipBuildingTests="True", SkipBuildingSamples="True")
        # NUKE appends a CI build suffix on GitHub. This dependency has an exact version.
        env.pop("GITHUB_ACTIONS", None)
        run("dotnet", "run", "--project", "nukebuild/_build.csproj", "--", "CreateNugetPackages",
            "--skip", "Clean", "--force-nuget-version", VERSION, env=env)
        packages = Path(work) / "artifacts" / "nuget"
        if not (packages / f"Avalonia.Desktop.{VERSION}.nupkg").is_file():
            raise RuntimeError(f"Missing pinned desktop package in {packages}")
        for package in packages.glob(f"*.{VERSION}.nupkg"):
            shutil.copy2(package, feed)
    print(f"Prepared {VERSION} in {feed}")


if __name__ == "__main__":
    main()
