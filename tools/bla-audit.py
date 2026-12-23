"""Audit copies of unsigned release inputs. Never promote files from this job."""
import hashlib
import json
import pathlib
import re
import subprocess
import sys
import tempfile
import zipfile
import shutil


def audit(path, expected):
    digest = hashlib.sha256(path.read_bytes()).hexdigest()
    output = subprocess.check_output([
        shutil.which("npx"), "--yes", "--ignore-scripts", "bla-agents@3.10.21",
        "audit", str(path), "--json"
    ])
    report = json.loads(output)
    kind = report["detectedFormat"]
    print(path.name, kind, report["protectionStatus"], digest, flush=True)
    if kind != expected or report["sha256"] != digest or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
        raise RuntimeError("Unexpected format or digest for " + path.name)
    pathlib.Path("bla-reports", path.name + ".json").write_bytes(output)


def main(exe, apk):
    pathlib.Path("bla-reports").mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory() as folder:
        binary = pathlib.Path(folder, "OpenSweep.exe")
        shutil.copyfile(exe, binary)
        audit(binary, "dotnet-managed")
        with zipfile.ZipFile(apk) as archive:
            names = [n for n in archive.namelist() if re.fullmatch(r"classes[0-9]*\.dex", n)]
            if "classes.dex" not in names or len(set(names)) != len(names):
                raise ValueError("Missing or ambiguous Android bytecode")
            for name in names:
                dex = pathlib.Path(folder, name)
                dex.write_bytes(archive.read(name))
                audit(dex, "android-dex")


if __name__ == "__main__":
    main(*sys.argv[1:])
