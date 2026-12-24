"""Convert .DocGOST, .sGOST or .ddGOST using the adjacent DocGOST2 executable."""
import argparse, os, subprocess
from pathlib import Path
p = argparse.ArgumentParser()
p.add_argument("source", type=Path)
p.add_argument("target", nargs="?", type=Path)
a = p.parse_args()
target = a.target or a.source.with_suffix(".v2.DocGOST" if a.source.suffix.lower()==".docgost" else ".xml")
exe = Path(__file__).resolve().with_name("DocGOST2.exe" if os.name=="nt" else "DocGOST2")
subprocess.run([exe, "convert", a.source, target], check=True)
print(target)
