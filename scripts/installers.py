"""Build a native desktop installer on the corresponding release runner."""
from pathlib import Path
import os
import plistlib
import shutil
import subprocess
import tempfile


def run(*args):
    subprocess.run(args, check=True)


def build(rid, source, output, version):
    output = output.resolve()
    with tempfile.TemporaryDirectory() as folder:
        stage = Path(folder)
        if rid == "win-x64":
            compiler = shutil.which("iscc") or Path(os.environ["ProgramFiles(x86)"]) / "Inno Setup 6/ISCC.exe"
            run(compiler, f"/DVersion={version}", f"/DPayload={source.resolve()}",
                f"/DDestination={output}", Path(__file__).with_name("desktop.iss"))
            return output / f"Testra-{version}-win-x64-Setup.exe"

        if rid == "osx-arm64":
            image = output / f"Testra-{version}-macOS-arm64.dmg"
            app = stage / "Testra.app"
            contents = app / "Contents"
            shutil.copytree(source, contents / "MacOS", symlinks=True)
            (contents / "Info.plist").write_bytes(plistlib.dumps({
                "CFBundleName": "Testra", "CFBundleExecutable": "Testra",
                "CFBundleIdentifier": "com.koznak.Testra", "CFBundlePackageType": "APPL",
                "CFBundleVersion": version, "CFBundleShortVersionString": version,
                "NSHighResolutionCapable": True,
            }))
            run("codesign", "--force", "--deep", "--sign", "-", app)
            run("codesign", "--verify", "--deep", app)
            (stage / "Applications").symlink_to("/Applications")
            run("hdiutil", "create", "-volname", "Testra", "-srcfolder", stage,
                "-format", "UDZO", "-ov", image)
            run("hdiutil", "verify", image)
            return image

        if rid != "linux-x64":
            raise ValueError(rid)
        package = output / f"testra_{version}_amd64.deb"
        stage.chmod(0o755)
        shutil.copytree(source, stage / "opt/testra", symlinks=True)
        for directory in ("DEBIAN", "usr/bin", "usr/share/applications"):
            (stage / directory).mkdir(parents=True)
        (stage / "usr/bin/testra").symlink_to("/opt/testra/Testra")
        (stage / "DEBIAN/control").write_text(f"""Package: testra
Version: {version}
Architecture: amd64
Maintainer: Testra <koznak@users.noreply.github.com>
Depends: libc6, libgcc-s1, libstdc++6, libfontconfig1, libx11-6, libxext6, libice6, libsm6, libxrandr2, libxi6, libxcursor1, libxrender1, libssl3 | libssl3t64, libicu-dev | libicu76 | libicu74 | libicu72 | libicu70, zlib1g
Description: Local-first API client and test runner
""")
        (stage / "usr/share/applications/testra.desktop").write_text("""[Desktop Entry]
Type=Application
Name=Testra
Exec=/opt/testra/Testra
Icon=applications-development
Terminal=false
Categories=Development;
""")
        run("dpkg-deb", "--root-owner-group", "-Zgzip", "--build", stage, package)
        run("dpkg-deb", "--info", package)
        return package
