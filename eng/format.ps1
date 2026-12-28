<#
.SYNOPSIS
    Formats the repository with dotnet format and puts type members in order, without letting it add [Obsolete] attributes.

.DESCRIPTION
    Runs 'dotnet format' on the samples solution, which includes every project in this repository.

    CS0612, CS0618, CS0672, CS1062 and CS1064 are excluded because, for these compiler warnings, dotnet format applies
    Roslyn's "Add [Obsolete]" code fix: it adds the [Obsolete] attribute to every member that uses (CS0612, CS0618,
    CS1062, CS1064) or overrides (CS0672) an obsolete API (https://github.com/dotnet/format/issues/1230). The exclusion
    only affects dotnet format; the compiler still reports these warnings when building.

    It then puts members in order with StyleCop's SA1201, SA1202, SA1204, SA1214 and SA1215. StyleCop is referenced only while
    this script runs (eng/member-order.props), and the projects are restored without it at the end. StyleCop's code fix
    moves about one member of a type at a time, so the script repeats it until nothing changes. A pass must only move lines:
    a file in which it adds or removes one (dotnet format can duplicate a member of a file that several target frameworks
    compile) goes back to how it was before that pass, with a warning. The code fix can't move a
    member past a preprocessor directive such as #if or #pragma, so -Verify keeps reporting those members.

    A moved member can compile and still behave differently: a static field can move above one that its initializer reads
    through a method, property or constructor, and the fields of a struct can change its memory layout.
    eng/check-reordered-members.cs looks for both. The script puts such a file back as it was, warns, and goes on, so
    -Verify keeps reporting it until it is put in order by hand or kept with a '#pragma warning disable'.

    The daily format workflow (.github/workflows/dotnet-format-daily.yml) runs this script and opens a pull request with
    the result. Running it yourself is optional.

.PARAMETER Target
    The solution or project to format. Defaults to samples/CommunityToolkit.Maui.Sample.slnx.

.PARAMETER Verify
    Changes nothing and fails when a file needs formatting or its members are out of order (dotnet format
    --verify-no-changes). Build first, or dotnet format reports errors for code that the source generators haven't written yet.

.EXAMPLE
    pwsh eng/format.ps1

.EXAMPLE
    pwsh eng/format.ps1 -Verify

.EXAMPLE
    pwsh eng/format.ps1 -Target src/CommunityToolkit.Maui/CommunityToolkit.Maui.csproj --verbosity diagnostic
    Arguments the script does not know go to dotnet format unchanged.
#>
[CmdletBinding()]
param(
    [string] $Target = (Join-Path $PSScriptRoot '..' 'samples' 'CommunityToolkit.Maui.Sample.slnx'),
    [switch] $Verify,
    [Parameter(ValueFromRemainingArguments)] [string[]] $FormatArguments = @()
)

$ErrorActionPreference = 'Stop'

$excludedDiagnostics = @('CS0612', 'CS0618', 'CS0672', 'CS1062', 'CS1064')
$memberOrderDiagnostics = @('SA1201', 'SA1202', 'SA1204', 'SA1214', 'SA1215')
# Each pass moves about one member of each type, so a type far out of order needs many passes.
$maximumOrderPasses = 200
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

function Invoke-DotNet([string[]] $Arguments, [string[]] $IncludedFiles) {
    if ($IncludedFiles) {
        # The file names go through standard input because a long list doesn't fit on a Windows command line.
        Write-Host "dotnet $($Arguments -join ' ') --include - ($($IncludedFiles.Count) files)"

        # dotnet format reads the names relative to the current folder, and these are relative to the repository root.
        Push-Location -LiteralPath $repositoryRoot
        try {
            $IncludedFiles | & dotnet @Arguments --include - | Out-Host
        }
        finally {
            Pop-Location
        }
    }
    else {
        Write-Host "dotnet $($Arguments -join ' ')"
        & dotnet @Arguments | Out-Host
    }

    return $LASTEXITCODE
}

function Get-SourceFileHashes {
    $paths = (git -C $repositoryRoot ls-files -z --cached --others --exclude-standard -- '*.cs') -split "`0"
    if ($LASTEXITCODE -ne 0) {
        throw "git ls-files failed in $repositoryRoot."
    }

    $hashes = @{}
    foreach ($path in $paths) {
        $fullPath = Join-Path $repositoryRoot $path
        if ($path -and (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
            $hashes[$path] = (Get-FileHash -LiteralPath $fullPath).Hash
        }
    }

    return $hashes
}

function Get-SortedLines([byte[]] $Content) {
    $text = [System.Text.Encoding]::UTF8.GetString($Content).Replace([string][char]0xFEFF, '')
    $lines = [string[]] @($text.Split("`n").Trim() | Where-Object { $_ })
    [System.Array]::Sort($lines, [System.StringComparer]::Ordinal)
    return $lines -join "`n"
}

# Someone can save a file while the script runs, so only the files that dotnet format says it changed are ever put back.
function Get-ReportedFiles([string] $ReportFolder) {
    $report = Get-Content -LiteralPath (Join-Path $ReportFolder 'format-report.json') -Raw | ConvertFrom-Json
    return @($report | ForEach-Object { [System.IO.Path]::GetRelativePath($repositoryRoot, $_.FilePath).Replace('\', '/') })
}

function Write-FileWarning([string] $Path, [string] $Message) {
    if ($env:GITHUB_ACTIONS) {
        Write-Host "::warning file=$Path::$Message"
    }
    else {
        Write-Warning "$($Path): $Message"
    }
}

# Puts back the files in which a moved member could change behavior. Such a move compiles, so at most a test would notice it.
function Restore-UnsafeMoves([hashtable] $OriginalContents, [hashtable] $ExpectedHashes, [string] $OriginalFolder) {
    $paths = @($OriginalContents.Keys | Sort-Object)
    if ($paths.Count -eq 0) {
        return
    }

    foreach ($path in $paths) {
        $originalCopy = Join-Path $OriginalFolder $path
        New-Item -ItemType Directory -Path (Split-Path $originalCopy) -Force | Out-Null
        [System.IO.File]::WriteAllBytes($originalCopy, $OriginalContents[$path])
    }

    Write-Host "Checking that no moved member changes behavior in $($paths.Count) files"
    Push-Location -LiteralPath $repositoryRoot
    try {
        $problems = @(& dotnet run (Join-Path $PSScriptRoot 'check-reordered-members.cs') -- $OriginalFolder $repositoryRoot)
        $checkExitCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }

    foreach ($path in $paths) {
        $prefix = "$($path): "
        $reasons = @($problems | Where-Object { "$_".StartsWith($prefix) } | ForEach-Object { "$_".Substring($prefix.Length) })
        if ($checkExitCode -eq 0 -and $reasons.Count -eq 0) {
            continue
        }

        $fullPath = Join-Path $repositoryRoot $path
        if ((Get-FileHash -LiteralPath $fullPath).Hash -ne $ExpectedHashes[$path]) {
            Write-FileWarning $path "Check the member order by hand: the file changed while the script ran, so it wasn't put back. $($reasons -join '; ')"
            continue
        }

        [System.IO.File]::WriteAllBytes($fullPath, $OriginalContents[$path])
        if ($reasons) {
            Write-FileWarning $path "Not reordered: $($reasons -join '; ')"
        }
    }

    if ($checkExitCode -ne 0) {
        $problems | Out-Host
        throw 'eng/check-reordered-members.cs failed, so the reordered files were put back.'
    }
}

# The order passes choose their own rules, and after the first pass their own files.
function Remove-Option([string[]] $Arguments, [string[]] $Options) {
    $isRemoving = $false
    foreach ($argument in $Arguments) {
        if ($argument.StartsWith('-')) {
            $isRemoving = ($argument -split '=')[0] -in $Options
        }

        if (-not $isRemoving) {
            $argument
        }
    }
}

$Target = (Resolve-Path -LiteralPath $Target).Path

# Homebrew's pwsh points DOTNET_ROOT at Homebrew's own .NET. With another 'dotnet' on the PATH, dotnet format then loads no
# references and silently skips most of its fixes.
$dotnetCommand = Get-Item -LiteralPath (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$dotnetFolder = ($dotnetCommand.ResolveLinkTarget($true) ?? $dotnetCommand).DirectoryName
if ($env:DOTNET_ROOT -and (Test-Path (Join-Path $dotnetFolder 'sdk'))) {
    $env:DOTNET_ROOT = $dotnetFolder
}

$arguments = @('format', $Target, '--exclude-diagnostics') + $excludedDiagnostics
if ($Verify) {
    $arguments += '--verify-no-changes'
}
$arguments += $FormatArguments

$formatExitCode = Invoke-DotNet $arguments
# -Verify goes on to check the member order, so that one run reports both.
if ($formatExitCode -ne 0 -and -not $Verify) {
    exit $formatExitCode
}

$orderArguments = @('format', 'analyzers', $Target, '--no-restore', '--diagnostics') + $memberOrderDiagnostics
if ($Verify) {
    $orderArguments += '--verify-no-changes'
}
$firstPassArguments = @(Remove-Option $FormatArguments '--diagnostics', '--no-restore', '--report')
$laterPassArguments = @(Remove-Option $firstPassArguments '--include')

$temporaryFolder = [System.IO.Directory]::CreateTempSubdirectory('format-').FullName
$reportFolder = Join-Path $temporaryFolder 'report'
# Each file as it was before the first pass that changed it, and the hash that the script left it with.
$originalContents = @{}
$expectedHashes = @{}

$previousCustomProps = $env:CustomAfterDirectoryBuildProps
try {
    $env:CustomAfterDirectoryBuildProps = Join-Path $PSScriptRoot 'member-order.props'

    $exitCode = Invoke-DotNet @('restore', $Target)

    if ($exitCode -eq 0 -and $Verify) {
        Write-Host 'Checking the member order'
        $exitCode = Invoke-DotNet ($orderArguments + $firstPassArguments)
    }

    # Null means every file; each later pass only needs the files that the pass before it changed.
    $filesToOrder = $null
    for ($pass = 1; $exitCode -eq 0 -and -not $Verify; $pass++) {
        if ($pass -gt $maximumOrderPasses) {
            throw "Members are still moving after $maximumOrderPasses passes, in:`n$($filesToOrder -join "`n")"
        }

        Write-Host "Member order pass $pass"
        $hashesBeforePass = Get-SourceFileHashes
        $contentsBeforePass = @{}
        foreach ($path in $hashesBeforePass.Keys) {
            $contentsBeforePass[$path] = [System.IO.File]::ReadAllBytes((Join-Path $repositoryRoot $path))
        }

        $passArguments = if ($pass -eq 1) { $firstPassArguments } else { $laterPassArguments }
        $exitCode = Invoke-DotNet ($orderArguments + $passArguments + @('--report', $reportFolder)) $filesToOrder

        $hashesAfterPass = Get-SourceFileHashes
        $changedFiles = @(Get-ReportedFiles $reportFolder |
            Where-Object { $hashesBeforePass.ContainsKey($_) -and $hashesAfterPass[$_] -ne $hashesBeforePass[$_] } |
            Sort-Object -Unique)
        $filesToOrder = @(foreach ($path in $changedFiles) {
            if (-not $originalContents.ContainsKey($path)) {
                $originalContents[$path] = $contentsBeforePass[$path]
            }

            $fullPath = Join-Path $repositoryRoot $path
            $linesAfterPass = Get-SortedLines ([System.IO.File]::ReadAllBytes($fullPath))
            if ([string]::Equals((Get-SortedLines $contentsBeforePass[$path]), $linesAfterPass, [System.StringComparison]::Ordinal)) {
                $expectedHashes[$path] = $hashesAfterPass[$path]
                $path
            }
            else {
                [System.IO.File]::WriteAllBytes($fullPath, $contentsBeforePass[$path])
                $expectedHashes[$path] = $hashesBeforePass[$path]
                Write-FileWarning $path 'Not reordered: the code fix added or removed lines'
            }
        })

        if ($filesToOrder.Count -eq 0) {
            break
        }
    }
}
finally {
    $env:CustomAfterDirectoryBuildProps = $previousCustomProps
    try {
        # Also after an error, so that no unchecked move stays behind.
        Restore-UnsafeMoves $originalContents $expectedHashes (Join-Path $temporaryFolder 'original')
    }
    finally {
        $restoreExitCode = Invoke-DotNet @('restore', $Target)
        Remove-Item -LiteralPath $temporaryFolder -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# A moved member can leave a newline at the end of a file that .editorconfig doesn't want there.
$reorderedFiles = @($originalContents.Keys | Sort-Object | Where-Object {
    $fullPath = Join-Path $repositoryRoot $_
    (Get-FileHash -LiteralPath $fullPath).Hash -eq $expectedHashes[$_] -and
    -not [System.Linq.Enumerable]::SequenceEqual([System.IO.File]::ReadAllBytes($fullPath), [byte[]] $originalContents[$_])
})
if ($exitCode -eq 0 -and $reorderedFiles) {
    $exitCode = Invoke-DotNet @('format', 'whitespace', $Target, '--no-restore') $reorderedFiles
}

$failures = @($formatExitCode, $exitCode, $restoreExitCode) -ne 0
exit ($failures ? $failures[0] : 0)
