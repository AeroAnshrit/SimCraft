$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/.."
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /out:SimCraftWorkbench.exe /r:System.Web.Extensions.dll /r:"$fx\WPF\PresentationFramework.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\WindowsBase.dll" /r:System.Xaml.dll gui\Workbench.cs gui\Meshing.cs gui\Flow.cs gui\Agent.cs gui\Fluid.cs gui\Console.cs
if ($LASTEXITCODE) {throw 'Compile failed'}
