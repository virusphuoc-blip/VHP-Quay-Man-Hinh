[CmdletBinding()]
param(
    [switch]$SmokeTest,
    [string]$CrtDir = $env:VHP_CRT_DIR
)
$ErrorActionPreference = 'Stop'
$exe = 'VHP - Quay Màn Hình.exe'
if (!$CrtDir) {
    $locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $locator) {
        $installs = & $locator -products '*' -property installationPath
        $CrtDir = $installs | ForEach-Object {
            Get-Item -Path "$_\VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT" -ErrorAction SilentlyContinue
        } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
}
if (!$CrtDir) { throw 'Pass -CrtDir with the path to the x64 Microsoft.VC*.CRT redistributable directory.' }
$CrtDir = (Resolve-Path -LiteralPath $CrtDir).Path
foreach ($dll in 'vcruntime140.dll','vcruntime140_1.dll','msvcp140.dll','concrt140.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $CrtDir $dll))) { throw "Missing $dll in $CrtDir" }
}

$target = if ($SmokeTest) { Join-Path $PSScriptRoot 'build\test' } else { Join-Path $PSScriptRoot 'VHP' }
$staging = Join-Path $PSScriptRoot ("build\publish-" + [guid]::NewGuid().ToString('N'))
$project = Join-Path $PSScriptRoot 'src\VhpRecorder.csproj'
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PortableBuild=true "-p:CrtDir=$CrtDir" "-p:SmokeTest=$($SmokeTest.IsPresent)" -o $staging
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
$files = @(Get-ChildItem -LiteralPath $staging -Recurse -File)
if ($files.Count -ne 1 -or $files[0].Name -ne $exe -or $files[0].Length -lt 20MB) {
    $files | Select-Object FullName, Length
    throw 'Expected a single self-contained executable.'
}
New-Item -ItemType Directory -Force -Path $target | Out-Null
Move-Item -LiteralPath $files[0].FullName -Destination (Join-Path $target $exe) -Force
Remove-Item -LiteralPath $staging
Get-Item -LiteralPath (Join-Path $target $exe) | Select-Object FullName,Length
