"""Show the checked internal mesh in ParaView, with patch boundaries."""
import os
from paraview.simple import OpenFOAMReader, GetActiveViewOrCreate, Show, Render

source = OpenFOAMReader(FileName=os.environ["SIMCRAFT_FOAM"])
source.MeshRegions = ["internalMesh"]
source.UpdatePipeline()
view = GetActiveViewOrCreate("RenderView")
display = Show(source, view)
display.Representation = "Surface With Edges"
display.DiffuseColor = [0.49, 0.78, 0.95]
display.EdgeColor = [0.08, 0.19, 0.31]
view.CameraPosition = [1, -2, 1]
view.CameraFocalPoint = [0, 0, 0]
view.CameraViewUp = [0, 0, 1]
view.ResetCamera()
Render(view)
print("SimCraft mesh cells:", source.GetDataInformation().GetNumberOfCells())
