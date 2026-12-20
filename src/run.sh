set -e
source /usr/lib/openfoam/openfoam2406/etc/bashrc || exit 1
set -e
for tool in blockMesh checkMesh icoFoam simpleFoam snappyHexMesh; do command -v "$tool" || exit 1; done
if [ "$1" = run ] || [ "$1" = mesh ]; then
  blockMesh > mesh.log 2>&1
  checkMesh > check.log 2>&1
  grep -q 'Mesh OK' check.log
  if [ "$1" = mesh ]; then exit 0; fi
  icoFoam > solve.log 2>&1
  grep -q '^End' solve.log
fi

if [ "$1" = pipe ]; then
  simpleFoam > solve.log 2>&1
  grep -q '^End' solve.log
fi
if [ "$1" = fluid ]; then
  blockMesh > mesh.log 2>&1
  snappyHexMesh -overwrite > snappy.log 2>&1
  checkMesh > check.log 2>&1
  grep -q 'Mesh OK' check.log
fi
