#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Unity,
    [string] $WorkRoot = [IO.Path]::GetTempPath()
)
$ErrorActionPreference = 'Stop'
$Unity = (Resolve-Path -LiteralPath $Unity).Path
$root = Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ('CsAsync-' + [guid]::NewGuid().ToString('N').Substring(0, 10))
$project = Join-Path $root 'Project'
Write-Host "Smoke artifacts: $root"
foreach ($part in 'Assets/Plugins','Assets/Editor','Packages','ProjectSettings') {
    New-Item -ItemType Directory -Path (Join-Path $project $part) -Force | Out-Null
}
$version = (Get-Item -LiteralPath $Unity).VersionInfo.ProductVersion.Split('_')[0]
Set-Content "$project/ProjectSettings/ProjectVersion.txt" "m_EditorVersion: $version"
Set-Content "$project/Packages/manifest.json" '{"dependencies":{}}'
Copy-Item "$PSScriptRoot/Smoke.cs" "$project/Assets/"
Copy-Item "$PSScriptRoot/SmokeEditor.cs" "$project/Assets/Editor/"

dotnet pack "$PSScriptRoot/../../src/CsAsync/CsAsync.csproj" -c Release -o "$root/package" -warnaserror
if ($LASTEXITCODE) { throw 'Packaging failed' }
$package = Get-ChildItem "$root/package" -Filter '*.nupkg'
$archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
try {
    $dll = $archive.GetEntry('lib/netstandard2.1/CsAsync.dll')
    if (!$dll -or !$archive.GetEntry('lib/net9.0/CsAsync.dll')) { throw 'Missing target in package' }
    [IO.Compression.ZipFileExtensions]::ExtractToFile($dll, "$project/Assets/Plugins/CsAsync.dll")
} finally {
    $archive.Dispose()
}

function Invoke-SmokeStage([string] $Name, [string] $Exe, [string] $Arguments, [string] $Marker) {
    $log = Join-Path $root "$Name.log"
    $argumentsWithLog = '-batchmode -nographics -logFile "{0}" {1}' -f $log, $Arguments
    $process = Start-Process -FilePath $Exe -ArgumentList $argumentsWithLog -PassThru -WindowStyle Hidden
    if (!$process.WaitForExit(600000)) {
        $process.Kill($true)
        throw "Timeout during $Name. See $log"
    }
    if ($process.ExitCode -ne 0 -or !(Test-Path $log) -or !(Select-String -Path $log -SimpleMatch $Marker -Quiet)) {
        throw "$Name failed with exit code $($process.ExitCode). See $log"
    }
    if ($Name -ne 'Build' -and @(Select-String -Path $log -Pattern '^CSASYNC OK ').Count -ne 10) {
        throw "Incomplete smoke checks. See $log"
    }
    Select-String -Path $log -Pattern '^CSASYNC ' | ForEach-Object { Write-Host $_.Line }
}

$editorArgs = '-projectPath "{0}" -buildTarget Win64 -executeMethod SmokeEditor.' -f $project
Invoke-SmokeStage 'Editor' $Unity ($editorArgs + 'Play') 'CSASYNC PASS WindowsEditor'
Invoke-SmokeStage 'Build' $Unity ($editorArgs + 'Build -quit') 'CSASYNC BUILD PASS Windows64 Mono'
Invoke-SmokeStage 'Player' "$project/Build/Smoke.exe" '' 'CSASYNC PASS WindowsPlayer'
