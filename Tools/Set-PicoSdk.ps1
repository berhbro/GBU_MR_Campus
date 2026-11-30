param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Local')]
    [string]$LocalPath,
    [Parameter(Mandatory = $true, ParameterSetName = 'Git')]
    [switch]$UseGit
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$manifestPath = Join-Path $projectRoot 'Packages\manifest.json'
$lockPath = Join-Path $projectRoot 'Packages\packages-lock.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json

if ($UseGit) {
    $dependency = 'https://github.com/Pico-Developer/PICO-Unity-Integration-SDK.git#release_3.4.0'
} else {
    $resolved = (Resolve-Path -LiteralPath $LocalPath).Path
    $info = Get-Content -LiteralPath (Join-Path $resolved 'package.json') -Raw | ConvertFrom-Json
    if ($info.name -ne 'com.unity.xr.picoxr' -or $info.version -ne '3.4.0') {
        throw 'Select the extracted PICO Integration SDK 3.4.0 package folder.'
    }
    $dependency = 'file:' + $resolved.Replace('\', '/')
}

$manifest.dependencies.'com.unity.xr.picoxr' = $dependency
$encoding = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 100) + "`n", $encoding)
if (Test-Path -LiteralPath $lockPath) {
    $lock = Get-Content -LiteralPath $lockPath -Raw | ConvertFrom-Json
    $lock.dependencies.PSObject.Properties.Remove('com.unity.xr.picoxr')
    [System.IO.File]::WriteAllText($lockPath, ($lock | ConvertTo-Json -Depth 100) + "`n", $encoding)
}
Write-Output "PICO dependency: $dependency"
Write-Output 'Open Unity, wait for package resolution, then check PICO under Android XR Plug-in Management.'
