"""Combine untouched app trees, including all license files, into one Windows ZIP."""
from pathlib import Path, PurePosixPath
from zipfile import ZipFile, ZIP_DEFLATED
from shutil import copyfileobj
import hashlib
import sys

def check(path, expected):
    with path.open('rb') as stream:
        digest = hashlib.file_digest(stream, 'sha256').hexdigest()
    if digest.lower() != expected.lower():
        raise ValueError(f'Checksum mismatch for {path}')

def include(out, path, folder, program):
    with ZipFile(path) as package:
        matches = [f for f in package.namelist() if f.lower().endswith(program)]
        if len(matches) != 1:
            raise ValueError(f'Expected one {program}, got {matches}')
        prefix = matches[0][:-len(program)]
        for entry in package.infolist():
            if entry.is_dir():
                continue
            name = entry.filename.replace(chr(92), '/')
            if not name.startswith(prefix) or '..' in PurePosixPath(name).parts or ':' in name:
                raise ValueError(f'Unexpected path {name}')
            dest = 'SimCraft/' + folder + name[len(prefix):]
            with package.open(entry) as src, out.open(dest, 'w') as target:
                copyfileobj(src, target, 1024 * 1024)

if __name__ == '__main__':
    core, cad, view, target = map(Path, sys.argv[1:5])
    check(cad, '333e18d60e1cbb1d72b1a829e3f4b9c598e88913e0b8089a121ae1570a8b2e7d')
    if len(sys.argv) > 5:
        check(view, sys.argv[5])
    with ZipFile(target, 'w', compression=ZIP_DEFLATED, compresslevel=5) as out:
        include(out, core, '', 'simcraftworkbench.exe')
        include(out, cad, 'apps/SolidCraft/', 'solidcraft.exe')
        include(out, view, 'apps/ParaView/', 'bin/paraview.exe')
        for name in ['apps/SolidCraft/solidcraft-cli.exe','apps/ParaView/bin/pvpython.exe',
                     'bin/simcraft.exe','README.md','gui/view.py','gui/grid.py']:
            out.getinfo('SimCraft/' + name)
    if target.stat().st_size >= 2**31:
        raise ValueError('Release archive exceeds GitHub per-asset limit.')
    with ZipFile(target) as bundle:
        bad = bundle.testzip()
        if bad:
            raise ValueError(bad)
