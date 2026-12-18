$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    if (!(Test-Path -LiteralPath 'out\Setup.exe')) { throw 'Run build.ps1 first.' }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $flags = @('/nologo','/codepage:65001','/target:exe','/platform:x64','/warnaserror+',
        '/main:Smoke','/out:out\Smoke.exe','/define:EXPORTER','/r:System.Windows.Forms.dll',
        '/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:System.Xml.Linq.dll',
        '/r:System.Web.Extensions.dll','/resource:out\Launch.exe,Launch','/resource:out\Setup.exe,Setup',
        '/resource:out\CodexDoctor.exe,Doctor')
    & $compiler @flags L.cs Window.cs Collector.cs Discovery.cs Export.cs Package.cs Smoke.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
    & .\out\Smoke.exe
    if ($LASTEXITCODE -ne 0) { throw 'Smoke tests failed' }
} finally {
    Pop-Location
}
