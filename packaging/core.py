"""Pack a built Windows application. Use an allowlist to exclude local runs."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import sys

root = Path(__file__).resolve().parents[1]
files = ['SimCraftWorkbench.exe', 'bin/simcraft.exe', 'README.md', 'LICENSE',
         'NOTICE', 'CONTRIBUTING.md', 'setup-ubuntu.sh', 'gui/grid.py', 'gui/view.py',
         'gui/meshing.png', 'gui/workbench.png', 'gui/results.png', 'gui/internal.png',
         'examples/pipe.sc', 'examples/pipe.json', 'examples/hollow.sc',
         'examples/hollow.json', 'examples/dual-inlet.stl', 'vendor/mcp-server/LICENSE-MIT']
with ZipFile(sys.argv[1], 'w', compression=ZIP_DEFLATED) as archive:
    for name in files:
        archive.write(root / name, name)
