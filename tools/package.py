"""Build CryoAtlas from source, verify the staged plugin and create a player ZIP."""
import argparse
import hashlib
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "src/CryoKit/CryoKit.csproj"
TEST = ROOT / "tools/PlanCheck/PlanCheck.csproj"
VERSION = ET.parse(PROJECT).findtext("PropertyGroup/Version")
PLUGIN = "BepInEx/plugins/CryoAtlas/"


def run(*args, cwd=ROOT):
    subprocess.run(["dotnet", *args], cwd=cwd, check=True)


def package(game):
    if not (game / "BepInEx/interop/Antarctic.dll").is_file():
        raise SystemExit("Expected a CRYO install with BepInEx interop assemblies.")
    if not re.fullmatch(r"\d+\.\d+\.\d+", VERSION or ""):
        raise SystemExit("Missing project version.")
    changelog = (ROOT / "CHANGELOG.md").read_text("utf-8-sig")
    release = re.search(r"^## " + re.escape(VERSION) + r" .*?(\d{4})-(\d{2})-(\d{2})", changelog, re.M)
    if not release:
        raise SystemExit("Add the release date to CHANGELOG.md.")
    timestamp = tuple(map(int, release.groups())) + (0, 0, 0)
    metadata = (PROJECT.parent / "PluginInfo.cs").read_text("utf-8-sig")
    if f'PluginVersion = "{VERSION}"' not in metadata:
        raise SystemExit("Check PluginInfo and project versions.")

    run("build", PROJECT, "-c", "Release", f"-p:GameDir={game}", "--nologo",
        "-p:DebugType=None", "-p:DebugSymbols=false", "-p:DefineConstants=TRACE",
        "-p:UseAppHost=false")
    run("build", TEST, "-c", "Release", "--nologo", "-p:UseAppHost=false")
    dll = (PROJECT.parent / "bin/Release/CryoAtlas.dll").read_bytes()
    if b"AutoTestBehaviour" in dll or b"GeometryDump" in dll or b"CryoAtlas.pdb" in dll:
        raise SystemExit("Release contains a test harness or debug path.")
    files = {
        PLUGIN + "CryoAtlas.dll": dll,
        PLUGIN + "Delta7.plan.gz": (ROOT / "data/Delta7.plan.gz").read_bytes(),
    }
    for name in ("安装与使用.txt", "README.md", "CONFIG.md", "CHANGELOG.md", "NOTICE.md", "LICENSE-CryoKit-MIT.txt"):
        text = (ROOT / name).read_text("utf-8-sig")
        if name == "安装与使用.txt":
            text = "\ufeff" + text.replace("\n", "\r\n")
        files[name] = text.encode("utf-8")
    for level in (1, 2):
        name = f"screenshots/delta7-l{level}-{VERSION}.png"
        files[name] = (ROOT / name).read_bytes()
    for name, contents in files.items():
        if name.endswith(".md"):
            for link in re.findall(r"\]\(([^)]+)\)", contents.decode("utf-8")):
                if not link.startswith(("https://", "#")) and link not in files:
                    raise SystemExit(f"Broken link in {name}: {link}")

    dest = ROOT / "dist"
    dest.mkdir(exist_ok=True)
    filename = f"CryoAtlas-{VERSION}-plugin.zip"
    with tempfile.TemporaryDirectory(dir=dest) as tmp:
        tmp = Path(tmp)
        archive = tmp / filename
        with zipfile.ZipFile(archive, "w") as z:
            for name in sorted(files):
                info = zipfile.ZipInfo(name, timestamp)
                info.create_system = 0
                info.external_attr = 0x20
                z.writestr(info, files[name], compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
        with zipfile.ZipFile(archive) as z:
            if z.testzip() or sorted(z.namelist()) != sorted(files):
                raise SystemExit("ZIP failed integrity check.")
            z.extractall(tmp / "install")
        for name, blob in files.items():
            if (tmp / "install" / name).read_bytes() != blob:
                raise SystemExit(f"ZIP round trip failed: {name}")
        run(TEST.parent / "bin/Release/net6.0/PlanCheck.dll", cwd=tmp / "install")
        digest = hashlib.sha256(archive.read_bytes()).hexdigest()
        # Moving a file out of TemporaryDirectory preserves its private Windows
        # ACL. Create the final file in dist so it inherits dist's permissions.
        with tempfile.NamedTemporaryFile(dir=dest, delete=False, suffix=".part") as out:
            staged = Path(out.name)
        try:
            shutil.copyfile(archive, staged)
            if hashlib.sha256(staged.read_bytes()).hexdigest() != digest:
                raise SystemExit("Staged archive failed integrity check.")
            staged.replace(dest / filename)
        finally:
            staged.unlink(missing_ok=True)
    (dest / (filename + ".sha256")).write_text(f"{digest}  {filename}\n", encoding="ascii")
    print(f"{dest / filename}\nSHA256 {digest}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path, help="CRYO directory (read-only build inputs)")
    package(parser.parse_args().game.resolve())
