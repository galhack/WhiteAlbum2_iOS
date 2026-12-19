#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""Run the Mac skip regression with local game data and disposable, shared save storage.

GODOT=/path/to/Godot python3 tests/mac_skip_integration.py ~/Documents/Wa2Res
"""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("resources", type=Path)
    parser.add_argument("--godot", default=os.getenv("GODOT", "godot"))
    parser.add_argument("--language", choices=["zh-Hans", "ja"], default="zh-Hans")
    args = parser.parse_args()
    godot = shutil.which(args.godot)
    dotnet = shutil.which("dotnet") or shutil.which(str(Path.home() / ".dotnet/dotnet"))
    if sys.platform != "darwin" or not godot or not dotnet:
        parser.error("Use macOS with Godot 4.5.1 .NET and .NET 9 installed")
    resources = args.resources.expanduser().resolve()
    if not (resources / "IC").is_dir():
        parser.error("Select the main game folder containing IC/")

    with tempfile.TemporaryDirectory(prefix="wa2-skip-qa-") as tmp:
        stage = Path(tmp) / "project"
        home = Path(tmp) / "home"
        home.mkdir()
        stage.mkdir()
        for name in ("addons", "assets", "scene", "script", "shader"):
            shutil.copytree(ROOT / name, stage / name, ignore=shutil.ignore_patterns("*.pak", "*.PAK"))
        for name in ("main.tscn", "wa2.csproj", "default_bus_layout.tres"):
            shutil.copyfile(ROOT / name, stage / name)
        (stage / "tests").mkdir()
        for name in ("tests/.gdignore", "tests/mac_skip_integration.gd"):
            shutil.copyfile(ROOT / name, stage / name)
        profile = Path(tmp).name
        project = (ROOT / "project.godot").read_text()
        if project.count('config/name="wa2"') != 1:
            raise SystemExit("Cannot isolate the game's data directory")
        (stage / "project.godot").write_text(project.replace('config/name="wa2"', f'config/name="{profile}"'))
        env = dict(os.environ, HOME=str(home), CFFIXED_USER_HOME=str(home), DOTNET_NOLOGO="1",
                   DOTNET_ROOT=str(Path(dotnet).resolve().parent),
                   DOTNET_CLI_HOME=str(home), DOTNET_CLI_TELEMETRY_OPTOUT="1",
                   DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="1",
                   DOTNET_GENERATE_ASPNET_CERTIFICATE="false", WA2_MAC_SKIP_PROFILE=profile,
                   NUGET_PACKAGES=os.getenv("NUGET_PACKAGES", str(Path.home() / ".nuget/packages")),
                   PATH=str(Path(dotnet).parent) + os.pathsep + os.environ["PATH"])
        subprocess.run([dotnet, "build", "wa2.csproj", "-v:q", "--disable-build-servers"], cwd=stage,
                       check=True, env=env, timeout=180)
        subprocess.run([godot, "--headless", "--path", ".", "--import"], cwd=stage, check=True, env=env,
                       timeout=180, stdout=subprocess.DEVNULL)
        phases = {"fresh": "1001", "replay": "1001", "route1": "2004", "route2": "2004",
                  "voice": "1002", "strict": "1002"}
        for phase, script in phases.items():
            env["WA2_MAC_SKIP_PHASE"] = phase
            run = subprocess.run([godot, "--path", ".", "--audio-driver", "Dummy", "--position", "-5000,-5000",
                                  "--fixed-fps", "60", "--disable-vsync", "--script", "tests/mac_skip_integration.gd",
                                  "--", "--resources", str(resources), "--language", args.language, "--play",
                                  "--start-script", script], cwd=stage, env=env, timeout=180,
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
            errors = 0
            for line in run.stdout.splitlines():
                if "WA2_SKIP_" in line:
                    print(line[:400], flush=True)
                elif "ERROR:" in line or "Exception:" in line:
                    errors += 1
                    if errors <= 5:
                        print(line[:400], file=sys.stderr)
            if errors or run.returncode or f"WA2_SKIP_OK {phase}" not in run.stdout:
                raise SystemExit(f"Skip regression failed in {phase}, exit {run.returncode}")


if __name__ == "__main__":
    main()
