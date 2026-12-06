"""Read the local property and quest tables shipped in the 5.5.0 IPA."""

import os
import plistlib
from pathlib import Path
import shutil
import subprocess
from zipfile import ZipFile


APP_ROOT = "Payload/MoleWorld.app/"


def read_plist(archive: ZipFile, name: str, *, trailer_size: int = 0):
    data = archive.read(APP_ROOT + name)
    if trailer_size:
        data = data[:-trailer_size]
    if not data.startswith((b"bplist00", b"<?xml")):
        executable = shutil.which("openssl")
        if not executable and os.name == "nt":
            git_openssl = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Git/usr/bin/openssl.exe"
            if git_openssl.is_file():
                executable = str(git_openssl)
        if not executable:
            raise RuntimeError("Reading the original DAT files needs the OpenSSL CLI (included with Git for Windows).")
        # Bundle data tables use this ASCII key, independent of player saves.
        key = b"39653543fa0d66aa".hex()
        result = subprocess.run(
            [executable, "enc", "-d", "-aes-128-ecb", "-K", key],
            input=data, capture_output=True, check=False,
        )
        if result.returncode:
            raise ValueError(f"Could not decode {name}: invalid table or padding.")
        data = result.stdout
    return plistlib.loads(data)


def read_table(archive: ZipFile, name: str) -> list[dict]:
    rows = read_plist(archive, name)
    if not isinstance(rows, list) or not all(isinstance(row, dict) for row in rows):
        raise ValueError(f"{name} does not contain a list of rows.")
    return rows
