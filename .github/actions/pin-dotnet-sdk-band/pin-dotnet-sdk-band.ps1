param(
    [Parameter(Mandatory)][string]$WorkloadSet,
    [string]$SdkVersion = '',
    [Parameter(Mandatory)][string]$GlobalJsonPath,
    [Parameter(Mandatory)][string]$OutputPath)
$ErrorActionPreference = 'Stop'

# [0-9], not \d: .NET's \d also matches non-ASCII digits. A preview set such as 12.0.100-preview.1.25555.1 has the band of its first three numbers.
if ($WorkloadSet -cnotmatch '^([0-9]+\.[0-9]+\.[0-9])[0-9]{2}(\.[0-9]+|-(preview|rc)(\.[0-9]+)+)?$') {
    throw "'$WorkloadSet' is not a workload set version such as 11.0.101.1 or 12.0.100-preview.1.25555.1."
}
$bandPrefix = $Matches[1]
if ($SdkVersion -and $SdkVersion -cnotmatch "^$([regex]::Escape($bandPrefix))[0-9]{2}(-[0-9A-Za-z.]+)?$") {
    throw "SDK $SdkVersion is not in the feature band of workload set $WorkloadSet; change both in shared.env."
}
$globalJson = Get-Content -Raw -LiteralPath $GlobalJsonPath | ConvertFrom-Json
$globalJson.sdk.version = "${bandPrefix}00"
$globalJson.sdk.rollForward = 'latestPatch'
$globalJson | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $GlobalJsonPath
"sdk-band=${bandPrefix}xx" | Add-Content -LiteralPath $OutputPath
