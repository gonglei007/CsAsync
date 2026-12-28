#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Unity,
    [ValidateSet('Dll', 'Upm', 'Git')][string] $Mode = 'Dll',
    [string] $Revision = 'unity-v0.1.0-preview.1',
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
Copy-Item "$PSScriptRoot/SmokeEditor.cs" "$project/Assets/Editor/"

$dependencies = @{}
$expected = 10
if ($Mode -eq 'Dll') {
    Copy-Item "$PSScriptRoot/Smoke.cs" "$project/Assets/"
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
} else {
    $expected = 21
    $id = 'com.gonglei.csasync'
    $package = "$PSScriptRoot/../../Packages/$id"
    if ($Mode -eq 'Git') {
        $dependencies[$id] = "https://github.com/gonglei007/CsAsync.git?path=/Packages/$id#$Revision"
    } else {
        Copy-Item -LiteralPath $package -Destination "$root/$id" -Recurse
        $dependencies[$id] = "file:../../$id"
    }
    Set-Content "$project/Assets/Smoke.cs" ("#define CSASYNC_UPM" + [char]10 + (Get-Content "$PSScriptRoot/Smoke.cs" -Raw))
    Copy-Item "$PSScriptRoot/UpmChecks.cs","$PSScriptRoot/SmokeOwner.cs","$package/Samples~/GettingStarted/CsAsyncExample.cs" "$project/Assets/"
}
@{dependencies = $dependencies} | ConvertTo-Json | Set-Content "$project/Packages/manifest.json"

function Invoke-SmokeStage([string] $Name, [string] $Exe, [string] $Arguments, [string] $Marker) {
    $log = Join-Path $root "$Name.log"
    $argumentsWithLog = '-batchmode -nographics -job-worker-count 2 -logFile "{0}" {1}' -f $log, $Arguments
    $process = Start-Process -FilePath $Exe -ArgumentList $argumentsWithLog -PassThru -WindowStyle Hidden
    if (!$process.WaitForExit(600000)) {
        $process.Kill($true)
        throw "Timeout during $Name. See $log"
    }
    if ($process.ExitCode -ne 0 -or !(Test-Path $log) -or !(Select-String -Path $log -SimpleMatch $Marker -Quiet)) {
        throw "$Name failed with exit code $($process.ExitCode). See $log"
    }
    if ($Name -ne 'Build' -and @(Select-String -Path $log -Pattern '^CSASYNC OK ').Count -ne $expected) {
        throw "Incomplete smoke checks. See $log"
    }
    if ($Mode -ne 'Dll' -and $Name -ne 'Build' -and !(Select-String -Path $log -Pattern '^CSASYNC OK play-session-exit' -Quiet)) {
        throw "Play session exit did not cancel its scope. See $log"
    }
    Select-String -Path $log -Pattern '^CSASYNC ' | ForEach-Object { Write-Host $_.Line }
}

$editorArgs = '-projectPath "{0}" -buildTarget Win64 -executeMethod SmokeEditor.' -f $project
Invoke-SmokeStage 'Editor' $Unity ($editorArgs + 'Play') 'CSASYNC PASS WindowsEditor'
if ($Mode -eq 'Git') {
    $locked = (Get-Content -Raw "$project/Packages/packages-lock.json" | ConvertFrom-Json).dependencies.$id
    if ($locked.source -ne 'git' -or $locked.version -ne $dependencies[$id] -or !$locked.hash) {
        throw 'Unexpected Git package lock'
    }
    Write-Host "Resolved $Revision to $($locked.hash)"
}
Invoke-SmokeStage 'Build' $Unity ($editorArgs + 'Build -quit') 'CSASYNC BUILD PASS Windows64 Mono'
Invoke-SmokeStage 'Player' "$project/Build/Smoke.exe" '' 'CSASYNC PASS WindowsPlayer'
