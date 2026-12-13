"""Compacta uma pasta em um zip (usado por gerar_instalador.sh)."""
import os
import sys
import zipfile

src, dst = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(dst, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for base, _, files in os.walk(src):
        for name in sorted(files):
            full = os.path.join(base, name)
            z.write(full, os.path.relpath(full, src).replace(os.sep, "/"))
