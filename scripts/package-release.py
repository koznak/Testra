"""Bundle tested publish directories without publishing a release."""
import argparse
import hashlib
from pathlib import Path
import shutil
import tempfile
from installers import build


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("rid", choices=["win-x64", "osx-arm64", "linux-x64"])
    parser.add_argument("publish", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--installer", action="store_true")
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1]
    args.output.mkdir(parents=True, exist_ok=True)
    windows = args.rid.startswith("win-")
    checksums = []
    for folder, binary in [("desktop", "Testra"), ("cli", "Testra.Cli")]:
        source = args.publish / folder
        if not (source / (binary + (".exe" if windows else ""))).is_file():
            raise FileNotFoundError(source / binary)
        with tempfile.TemporaryDirectory() as temp:
            staging = Path(temp) / "Testra"
            shutil.copytree(source, staging)
            shutil.copytree(root / "examples", staging / "examples")
            (staging / "docs").mkdir()
            for name in ("migration.md", "user-guide.md", "cli.md", "operations.md", "test-studio-pilot.md"):
                shutil.copy(root / "docs" / name, staging / "docs")
            (staging / "docs/images").mkdir()
            for name in ("testra-home.png", "scenario-diagnosis.png"):
                shutil.copy(root / "docs/images" / name, staging / "docs/images")
            (staging / "scripts").mkdir()
            shutil.copy(root / "scripts/pilot-api.py", staging / "scripts")
            shutil.copy(root / "SECURITY.md", staging)
            shutil.copy(root / "LICENSE", staging)
            archive = Path(shutil.make_archive(str(args.output / f"Testra-{folder}-{args.rid}"),
                                               "zip" if windows else "gztar", temp, "Testra"))
        with archive.open("rb") as stream:
            digest = hashlib.sha256()
            for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(chunk)
        checksums.append(f"{digest.hexdigest()}  {archive.name}\n")
    if args.installer:
        installer = build(args.rid, args.publish / "desktop", args.output, "1.0.0")
        with installer.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256")
        checksums.append(f"{digest.hexdigest()}  {installer.name}\n")
    (args.output / f"SHA256SUMS-{args.rid}.txt").write_text("".join(checksums), encoding="ascii", newline="\n")


if __name__ == "__main__":
    main()
