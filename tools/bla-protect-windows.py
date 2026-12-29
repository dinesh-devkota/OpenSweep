"""Stage and structurally verify BLA's overlay on an unsigned managed executable."""
import argparse
import hashlib
import json
import pathlib
import shutil
import subprocess
import tempfile

BLA_PACKAGE = "bla-agents@3.10.21"


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def run_bla(npx, *args):
    result = subprocess.run(
        [npx, "--yes", "--ignore-scripts", BLA_PACKAGE, *map(str, args), "--json"],
        check=True, capture_output=True, text=True, timeout=300,
    )
    return json.loads(result.stdout)


def stage_protection(source, destination, report_path, runner=run_bla):
    source = pathlib.Path(source).resolve(strict=True)
    destination = pathlib.Path(destination).resolve()
    report_path = pathlib.Path(report_path).resolve()
    if len({source, destination, report_path}) != 3:
        raise ValueError("Source, destination and report must be distinct")
    if destination.exists() or report_path.exists():
        raise FileExistsError("Staging output or report already exists")
    original = source.read_bytes()
    destination.parent.mkdir(parents=True, exist_ok=True)
    report_path.parent.mkdir(parents=True, exist_ok=True)
    npx = shutil.which("npx")
    if not npx:
        raise RuntimeError("npx is required")

    with tempfile.TemporaryDirectory(dir=destination.parent) as folder:
        staged = pathlib.Path(folder, source.name)
        protection = runner(npx, "protect", source, "--output", staged, "--intensity", "balanced")
        if protection.get("detectedFormat") != "dotnet-managed":
            raise RuntimeError("BLA did not recognize a managed assembly")
        protected = staged.read_bytes()
        # This version's .NET shield appends an overlay. Refuse a different
        # transformation until it has been reviewed and tested.
        if not protected.startswith(original) or len(protected) <= len(original):
            raise RuntimeError("Expected an appended BLA overlay")
        if (protection.get("originalSha256") != sha256(original)
                or protection.get("protectedSha256") != sha256(protected)
                or source.read_bytes() != original):
            raise RuntimeError("BLA input or output digest mismatch")
        verification = runner(npx, "verify", staged, source)
        if verification.get("overallPassed") is not True:
            raise RuntimeError("BLA structural verification failed")
        if staged.read_bytes() != protected or source.read_bytes() != original:
            raise RuntimeError("BLA verification modified an input or staged file")
        summary = {
            "package": BLA_PACKAGE,
            "intensity": "balanced",
            "format": "dotnet-managed",
            "originalSha256": sha256(original),
            "protectedSha256": sha256(protected),
            "originalBytes": len(original),
            "protectedBytes": len(protected),
            "structuralVerificationPassed": True,
            "runtimeEquivalence": "Requires Windows WPF startup and regression checks",
        }
        # Publish only verified staging output. The release workflow signs later.
        with destination.open("xb") as output:
            output.write(protected)
        with report_path.open("x", encoding="utf-8") as output:
            json.dump(summary, output, indent=2)
            output.write("\n")
    return summary


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=pathlib.Path)
    parser.add_argument("destination", type=pathlib.Path)
    parser.add_argument("report", type=pathlib.Path)
    args = parser.parse_args()
    print(json.dumps(stage_protection(args.source, args.destination, args.report), indent=2))
