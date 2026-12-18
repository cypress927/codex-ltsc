$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The x64 .NET Framework compiler is required.' }

function New-MigrationIcon {
    Add-Type -AssemblyName System.Drawing
    $image = [Drawing.Bitmap]::new(64,64)
    $g = [Drawing.Graphics]::FromImage($image)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $bg = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(0,106,97))
    $pen = [Drawing.Pen]::new([Drawing.Color]::White,5)
    $pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
    $pen.StartCap = $pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
    try {
        $g.FillEllipse($bg,0,0,64,64)
        $g.DrawLine($pen,14,23,48,23)
        $g.DrawLine($pen,39,14,48,23)
        $g.DrawLine($pen,39,32,48,23)
        $g.DrawLine($pen,16,41,50,41)
        $g.DrawLine($pen,25,32,16,41)
        $g.DrawLine($pen,25,50,16,41)
        $stream = [IO.File]::Create((Join-Path $PSScriptRoot 'out\transfer.ico'))
        $icon = [Drawing.Icon]::FromHandle($image.GetHicon())
        try { $icon.Save($stream) } finally { $stream.Dispose(); $icon.Dispose() }
    } finally { $pen.Dispose(); $bg.Dispose(); $g.Dispose(); $image.Dispose() }
}

function Build-MigrationExe([string]$Name, [string[]]$Sources) {
    $flags = @('/nologo','/codepage:65001','/utf8output','/target:winexe','/optimize+','/platform:x64',
        '/warnaserror+','/win32manifest:asInvoker.manifest','/win32icon:out\transfer.ico',
        '/r:System.Windows.Forms.dll','/r:System.Drawing.dll',"/out:out\$Name.exe")
    & $compiler @flags L.cs @Sources
    if ($LASTEXITCODE -ne 0) { throw "Could not compile $Name" }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'out')) | Out-Null
    New-MigrationIcon
    Build-MigrationExe 'CodexDoctor' @('Doctor.cs','DoctorProcess.cs','DoctorWindow.cs','DoctorLive.cs',
        'DoctorCore.cs','DoctorStartup.cs','DoctorExtensions.cs','DoctorTools.cs','/r:System.Web.Extensions.dll')
    Build-MigrationExe 'Launch' @('Launch.cs','DoctorPrompt.cs')
    $shared = @('Window.cs','Package.cs','/r:System.IO.Compression.dll')
    Build-MigrationExe 'Setup' ($shared + @('Installer.cs','DoctorPrompt.cs','/r:Microsoft.CSharp.dll'))
    if ((Get-Item -LiteralPath 'out\Setup.exe').Length -ge 65504) { throw 'Installer header too large' }
    Build-MigrationExe 'CodexMigration' ($shared + @(
        'Collector.cs','Discovery.cs','Export.cs','/define:EXPORTER',
        '/r:System.Xml.Linq.dll','/r:System.Web.Extensions.dll',
        '/resource:out\Launch.exe,Launch','/resource:out\Setup.exe,Setup','/resource:out\CodexDoctor.exe,Doctor'
    ))
    $sums = foreach ($name in 'CodexMigration.exe','CodexDoctor.exe') {
        $digest = (Get-FileHash -LiteralPath "out\$name" -Algorithm SHA256).Hash.ToLowerInvariant()
        "$digest  $name"
    }
    $sums | Set-Content -LiteralPath 'out\SHA256SUMS.txt' -Encoding ASCII
    Get-Item -LiteralPath 'out\CodexMigration.exe','out\CodexDoctor.exe','out\SHA256SUMS.txt' | Select-Object FullName,Length
} finally {
    Pop-Location
}
