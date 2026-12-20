"""Open a local SimCraft case at the final time, colored by velocity magnitude."""
import os
from paraview.simple import (OpenFOAMReader, GetAnimationScene, GetActiveViewOrCreate,
                             Show, ColorBy, Render, GetColorTransferFunction)
reader = OpenFOAMReader(FileName=os.environ["SIMCRAFT_FOAM"])
reader.MeshRegions = ["internalMesh"]
reader.CellArrays = ["U", "p"]
scene = GetAnimationScene()
scene.UpdateAnimationUsingDataTimeSteps()
scene.GoToLast()
reader.UpdatePipeline(time=scene.AnimationTime)
view = GetActiveViewOrCreate("RenderView")
display = Show(reader, view)
view.ViewTime = scene.AnimationTime
display.Representation = "Surface"
ColorBy(display, ("CELLS", "U", "Magnitude"))
display.RescaleTransferFunctionToDataRange(True, False)
lut = GetColorTransferFunction("U")
lut.ApplyPreset("Cool to Warm", True)
display.SetScalarBarVisibility(view, True)
view.CameraParallelProjection = 1
view.CameraPosition = [0, 0, 1]
view.CameraFocalPoint = [0, 0, 0]
view.CameraViewUp = [0, 1, 0]
view.ResetCamera()
Render(view)
print("SimCraft", scene.AnimationTime, reader.GetDataInformation().GetNumberOfCells(),
      reader.CellData["U"].GetRange(-1))

