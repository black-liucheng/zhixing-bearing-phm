"""Assemble a portable x64 player and an isolated, offline Python runtime."""
import argparse
import hashlib
from importlib.metadata import distribution
import json
from pathlib import Path
import shutil
import sys
from zipfile import ZIP_DEFLATED, ZipFile

ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / "tools"
LOCK = TOOLS / "inspection-runtime.txt"


def copy(source, dest):
    dest.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, dest)


def runtime(dest):
    base = Path(sys.base_prefix)
    if sys.platform != "win32" or sys.maxsize <= 2**32 or sys.version_info[:3] != (3, 14, 3):
        raise RuntimeError("Build with 64-bit Windows CPython 3.14.3")
    for name in ("python.exe", "python3.dll", "python314.dll", "vcruntime140.dll",
                 "vcruntime140_1.dll", "LICENSE.txt"):
        copy(base / name, dest / name)
    for file in (base / "DLLs").iterdir():
        if file.suffix in (".pyd", ".dll") and not file.name.startswith(("_test", "tk", "_tk", "tcl")):
            copy(file, dest / "DLLs" / file.name)
    lib = base / "Lib"
    with ZipFile(dest / "python314.zip", "w", ZIP_DEFLATED) as std:
        for file in lib.rglob("*.py"):
            path = file.relative_to(lib)
            if not {"site-packages", "test", "tests", "idlelib", "ensurepip", "tkinter", "turtledemo"}.intersection(path.parts):
                std.write(file, path.as_posix())
    for line in LOCK.read_text("utf-8").splitlines():
        if not line or line.startswith("#"):
            continue
        name, expected = line.split("==")
        dist = distribution(name)
        if dist.version != expected:
            raise RuntimeError(f"Expected {line}, found {dist.version}")
        print(line, flush=True)
        for file in dist.files:
            if (file.is_absolute() or {"..", "__pycache__", "tests", "test"}.intersection(file.parts)
                    or file.suffix in (".whl", ".lib", ".pyc", ".pdb", ".pyi", ".pth")
                    or file.name == "direct_url.json" or file.parts[:2] == ("torch", "include")):
                continue
            copy(dist.locate_file(file), dest / "site-packages" / file)
    (dest / "python314._pth").write_text("python314.zip\n.\nDLLs\nsite-packages\n../Service\n", encoding="ascii")
    copy(LOCK, dest / LOCK.name)


def service(dest):
    for name in ("scenario_server.py", "export_cases.py", "model/best.pt", "model/train.py",
                 "model/input_spec.py", "model/inference_service.py", "rules/__init__.py", "rules/workorder.py",
                 "rules/warning_rules.py", "rules/decision_policy.py", "rules/game_process_score.py", "data/scenario.json"):
        copy(ROOT / name, dest / name)
    for file in (ROOT / "scenario").glob("*.py"):
        copy(file, dest / "scenario" / file.name)
    for case in (ROOT / "data/cases").iterdir():
        if case.is_dir():
            for name in ("meta.json", "wave.csv"):
                copy(case / name, dest / "data/cases" / case.name / name)
    copy(TOOLS / "launch_inspection.py", dest / "launch_inspection.py")
    files = {file.relative_to(dest).as_posix(): hashlib.sha256(file.read_bytes()).hexdigest()
             for file in dest.rglob("*") if file.is_file() and file.suffix in (".pt", ".csv", ".json")
             and file.name != "manifest.json" and "results" not in file.parts}
    (dest / "manifest.json").write_text(json.dumps(files, indent=2), encoding="utf-8")


def archive(output, target):
    # Never ship rehearsal logs, issued orders or the developer's package cache.
    with ZipFile(target, "x", ZIP_DEFLATED, compresslevel=4) as bundle:
        for item in ("Runtime", "Service", "Player", "启动检修.bat", "仅回放.bat", "使用说明.txt"):
            source = output / item
            for file in sorted(source.rglob("*")) if source.is_dir() else [source]:
                path = file.relative_to(output)
                if not file.is_file() or path.parts[:3] == ("Service", "data", "results") or "__pycache__" in path.parts:
                    continue
                bundle.write(file, "ZhixingInspection/" + path.as_posix())
    with ZipFile(target) as bundle:
        bad = bundle.testzip()
        if bad:
            raise ValueError("CRC error: " + bad)
        print(f"Verified {len(bundle.filelist)} files, {target.stat().st_size} bytes")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("destination", type=Path)
    parser.add_argument("--player", type=Path, help="Directory containing BearingPHM.exe")
    parser.add_argument("--runtime-only", action="store_true", help="Prepare Python before the player build finishes")
    parser.add_argument("--zip", type=Path, help="Create and verify a new portable ZIP")
    args = parser.parse_args()
    output = args.destination.resolve()
    if args.runtime_only or not (output / "Runtime/python314._pth").is_file():
        if (output / "Runtime").exists():
            raise RuntimeError("Use an empty output directory for a new runtime")
        runtime(output / "Runtime")
    service(output / "Service")
    if args.runtime_only:
        return
    if not args.player or not (args.player / "BearingPHM.exe").is_file():
        parser.error("Pass --player pointing to the standalone build")
    replay = Path("BearingPHM_Data/StreamingAssets/cases.json")
    if (args.player / replay).read_bytes() != (ROOT.parent / "unity-client/Assets/StreamingAssets/cases.json").read_bytes():
        raise ValueError("Player replay data differs from the source")
    shutil.copytree(args.player, output / "Player", dirs_exist_ok=True,
                    ignore=shutil.ignore_patterns("*DoNotShip*", "*BackUpThisFolder*", "*.pdb"))
    (output / "启动检修.bat").write_text(
        '@echo off\nsetlocal\nchcp 65001 >nul\ncd /d "%~dp0"\n'
        '"Runtime\\python.exe" -I -B -X utf8 "Service\\launch_inspection.py"\n'
        'if errorlevel 1 pause\n', encoding="ascii")
    (output / "仅回放.bat").write_text(
        '@echo off\ncd /d "%~dp0"\nstart "" "Player\\BearingPHM.exe" -inspection-replay\n', encoding="ascii")
    copy(TOOLS / "inspection-guide.txt", output / "使用说明.txt")
    if args.zip:
        archive(output, args.zip.resolve())
    print("Ready:", output)


if __name__ == "__main__":
    main()
