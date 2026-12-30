"""Check that the .NET tool carries the published skill tree exactly once."""

import sys
from pathlib import Path
from zipfile import ZipFile


def verify(package):
    with ZipFile(package) as archive:
        names = archive.namelist()
        assert not any(name.startswith(("content/", "contentFiles/")) for name in names)
        for file in Path("skills").rglob("*"):
            if file.is_file():
                matches = [name for name in names if name.endswith("/" + file.as_posix())]
                assert len(matches) == 1 and matches[0].startswith("tools/"), file
                assert archive.read(matches[0]) == file.read_bytes(), file


if __name__ == "__main__":
    package, = Path(sys.argv[1] if len(sys.argv) > 1 else "artifacts").glob("*.nupkg")
    verify(package)
