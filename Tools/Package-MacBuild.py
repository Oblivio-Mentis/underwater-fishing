"""Package a local Unity .app for a crew playtest, on Windows or macOS."""

import argparse
import os
from pathlib import Path
import plistlib
import shutil
import stat
import tempfile
import zipfile


MACH_O = {bytes.fromhex(value) for value in (
    "feedface", "cefaedfe", "feedfacf", "cffaedfe",
    "cafebabe", "bebafeca", "cafebabf", "bfbafeca",
)}


def add_path(archive, path, name):
    if path.is_symlink():
        entry = zipfile.ZipInfo(name)
        entry.create_system = 3
        entry.external_attr = (stat.S_IFLNK | 0o777) << 16
        archive.writestr(entry, os.readlink(path).replace(os.sep, "/"))
        return

    entry = zipfile.ZipInfo.from_file(path, name)
    entry.create_system = 3
    if path.is_dir():
        entry.external_attr = ((stat.S_IFDIR | 0o755) << 16) | 0x10
        archive.writestr(entry, b"")
        return

    with path.open("rb") as source:
        header = source.read(4)
        source.seek(0)
        executable = header in MACH_O or header.startswith(b"#!")
        entry.external_attr = (stat.S_IFREG | (0o755 if executable else 0o644)) << 16
        entry.compress_type = zipfile.ZIP_DEFLATED
        with archive.open(entry, "w") as destination:
            shutil.copyfileobj(source, destination, length=1024 * 1024)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("app", type=Path, help="path to the built .app directory")
    parser.add_argument("zip", type=Path, help="new ZIP file outside the .app")
    args = parser.parse_args()
    app = args.app.resolve(strict=True)
    output = args.zip.resolve()
    if app.suffix != ".app" or output.suffix.lower() != ".zip" or app in output.parents:
        parser.error("Pass a .app directory and a .zip destination outside it.")
    if output.exists():
        parser.error(f"Archive already exists: {output}")
    contents = app / "Contents"
    with (contents / "Info.plist").open("rb") as source:
        executable = contents / "MacOS" / plistlib.load(source)["CFBundleExecutable"]
    if not executable.is_file():
        parser.error(f"Bundle executable missing: {executable}")
    app_id = Path(__file__).resolve().parents[1] / "steam_appid.txt"
    with tempfile.TemporaryDirectory(dir=output.parent) as temp:
        staged = Path(temp) / "build.zip"
        with zipfile.ZipFile(staged, "w") as archive:
            for path in (app, *sorted(app.rglob("*"))):
                add_path(archive, path, path.relative_to(app.parent).as_posix())
            add_path(archive, app_id, app_id.name)
        with zipfile.ZipFile(staged) as archive:
            failed = archive.testzip()
            if failed is not None:
                raise ValueError(f"ZIP checksum mismatch: {failed}")
        os.link(staged, output)
    print(output)


if __name__ == "__main__":
    main()
