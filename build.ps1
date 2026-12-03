param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'publish'))

$ErrorActionPreference = 'Stop'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
New-Item -ItemType Directory -Path $output -Force | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $executable = Join-Path $output 'ScreenDragBox.exe'
    & $compiler /nologo /warnaserror+ /codepage:65001 /target:winexe /optimize+ /platform:anycpu `
        "/out:$executable" /win32icon:ScreenDragBox.ico /win32manifest:ScreenDragBox.manifest `
        /reference:Accessibility.dll /reference:System.Runtime.Serialization.dll `
        Program.cs GlobalMouse.cs FrameOverlay.cs FramePalette.cs DesktopMarquee.cs AppSettings.cs HotKeyWindow.cs SettingsWindow.cs
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
    Get-Item -LiteralPath $executable
} finally {
    Pop-Location
}
