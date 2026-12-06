"""Verify and archive a NativeAOT Finder bundle produced by the Apple .NET SDK."""
import argparse
from pathlib import Path
import plistlib
import re
import subprocess
import tempfile


def package(app: Path, archive: Path, arch: str) -> None:
    app = app.resolve(strict=True)
    if not app.is_dir() or app.suffix != ".app":
        raise ValueError(f"Expected the Apple SDK's published .app, received {app}")
    contents = app / "Contents"
    metadata = plistlib.loads((contents / "Info.plist").read_bytes())
    name = metadata["CFBundleExecutable"]
    if (metadata.get("CFBundleIdentifier") != "org.moleworld.manor" or
            metadata.get("CFBundlePackageType") != "APPL" or not name or Path(name).name != name):
        raise ValueError("Invalid MoleWorld bundle identity or executable")
    executable = contents / "MacOS" / name
    if not executable.is_file():
        raise FileNotFoundError(executable)

    runtime_files = {"libcoreclr.dylib", "libhostfxr.dylib", "libhostpolicy.dylib", "libmonosgen-2.0.dylib",
                     "MoleWorld.Client.dll", "MoleWorld.Simulation.dll", "System.Private.CoreLib.dll"}
    for file in contents.rglob("*"):
        if file.name in runtime_files:
            raise ValueError(f"Managed runtime payload in NativeAOT release: {file.name}")

    resources = contents / "Resources" / "wind-assets"
    for name in ["mole.catalog", "engine.catalog"]:
        if not (resources / name).is_file():
            raise FileNotFoundError(resources / name)
    if not any(resources.glob("*.bundle")):
        raise ValueError("Missing WindEngine resource bundles")

    apple_arch = {"arm64": "arm64", "x64": "x86_64"}[arch]
    subprocess.run(["xcrun", "lipo", "-verify_arch", apple_arch, str(executable)], check=True)
    header = subprocess.check_output(["xcrun", "otool", "-arch", apple_arch, "-hv", str(executable)], text=True)
    sections = subprocess.check_output(["xcrun", "otool", "-arch", apple_arch, "-l", str(executable)], text=True)
    if not re.search(r"\bEXECUTE\b", header):
        raise ValueError(f"Missing executable Mach-O slice for {apple_arch}")
    # Apple SDK links ILC's static archive into the main binary. R2R shared-library payloads do not pass this check.
    if not re.search(r"sectname __managedcode\s+segname __TEXT\s+addr 0x[0-9A-Fa-f]+\s+size 0x0*[1-9A-Fa-f]", sections):
        raise ValueError(f"Main executable has no NativeAOT __TEXT,__managedcode code for {apple_arch}")

    archive = archive.resolve()
    archive.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=archive.parent) as work:
        staged = Path(work) / archive.name
        # Keep the emitted bundle, framework symlinks, executable modes and code-signature files intact.
        subprocess.run(["/usr/bin/ditto", "-c", "-k", "--keepParent", "--sequesterRsrc", str(app), str(staged)],
                       check=True)
        staged.replace(archive)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("app", type=Path)
    parser.add_argument("archive", type=Path)
    parser.add_argument("--arch", choices=("arm64", "x64"), required=True)
    args = parser.parse_args()
    package(args.app, args.archive, args.arch)
