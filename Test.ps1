$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('Smalllab startup tests ' + [Guid]::NewGuid().ToString('N'))
$testApp = Join-Path $testDirectory 'StartupTests.exe'
New-Item -ItemType Directory -Path $testDirectory | Out-Null
try {
    $sources = @('SmalllabTunnel.cs', 'TrayIcons.cs', 'TrayMenu.cs', 'StartupRegistration.cs', 'tests\StartupTests.cs') |
        ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $compiler /nologo /target:exe /main:StartupTests /platform:x64 /warnaserror+ /codepage:65001 `
        /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "/out:$testApp" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & $testApp
    if ($LASTEXITCODE -ne 0) { throw 'Startup tests failed.' }
}
finally {
    if (Test-Path -LiteralPath $testApp) { Remove-Item -LiteralPath $testApp }
    Remove-Item -LiteralPath $testDirectory
}
