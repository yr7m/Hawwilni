$ErrorActionPreference = 'Stop'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force bin | Out-Null

& $csc /nologo /codepage:65001 /out:bin\tests.exe tests\ConverterTests.cs src\Converter.cs src\WordTracker.cs src\LayoutGuess.cs
if ($LASTEXITCODE -ne 0) { throw 'tests build failed' }
& .\bin\tests.exe
if ($LASTEXITCODE -ne 0) { throw 'tests failed' }

if (-not (Test-Path assets\icon.ico)) { & .\tools\make-icon.ps1 -Root $PSScriptRoot }
$common = '/nologo', '/codepage:65001', '/optimize', '/target:winexe', '/platform:anycpu', '/win32icon:assets\icon.ico', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll'

& $csc @common /out:bin\Hawwilni.exe /resource:assets\ArefRuqaa-Regular.ttf,Ruqaa.ttf src\*.cs
if ($LASTEXITCODE -ne 0) { throw 'app build failed' }

# Setup.exe carries the app inside it.
& $csc @common /out:bin\Setup.exe /resource:bin\Hawwilni.exe,Hawwilni.exe setup\Setup.cs src\Installer.cs
if ($LASTEXITCODE -ne 0) { throw 'setup build failed' }
Write-Host 'Built bin\Hawwilni.exe and bin\Setup.exe'

# Ready-to-share files: the Windows installer, and the Mac source to build on a Mac.
Add-Type -AssemblyName System.IO.Compression.FileSystem
Remove-Item dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory dist | Out-Null
Copy-Item bin\Setup.exe "dist\Hawwilni-Windows-Setup.exe"
# Entries written by hand: .NET Framework puts "\" in zip paths, which a Mac reads as part of the file name.
$zip = [IO.Compression.ZipFile]::Open("$PSScriptRoot\dist\Hawwilni-Mac.zip", 'Create')
foreach ($f in Get-ChildItem mac -File) { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, "Hawwilni-Mac/$($f.Name)") | Out-Null }
$zip.Dispose()
# Mark entries as made on Unix with real permissions, so Install.command and build.sh stay runnable after unzipping on a Mac.
$bytes = [IO.File]::ReadAllBytes("$PSScriptRoot\dist\Hawwilni-Mac.zip")
$eocd = $bytes.Length - 22
if ([BitConverter]::ToUInt32($bytes, $eocd) -ne 0x06054b50) { throw 'zip has a comment: end record not found' }
$p = [BitConverter]::ToUInt32($bytes, $eocd + 16)
for ($n = [BitConverter]::ToUInt16($bytes, $eocd + 10); $n -gt 0; $n--) {   # MarkUnix
    $nameLen = [BitConverter]::ToUInt16($bytes, $p + 28)
    $name = [Text.Encoding]::UTF8.GetString($bytes, $p + 46, $nameLen)
    $mode = if ($name -match '\.(command|sh)$') { 0x81ED } else { 0x81A4 }   # regular file, 755 / 644
    $bytes[$p + 5] = 3                                                      # host: Unix
    [BitConverter]::GetBytes([uint32]($mode * 65536)).CopyTo($bytes, $p + 38)
    $p += 46 + $nameLen + [BitConverter]::ToUInt16($bytes, $p + 30) + [BitConverter]::ToUInt16($bytes, $p + 32)
}
[IO.File]::WriteAllBytes("$PSScriptRoot\dist\Hawwilni-Mac.zip", $bytes)
Write-Host 'Packed dist\Hawwilni-Windows-Setup.exe and dist\Hawwilni-Mac.zip'