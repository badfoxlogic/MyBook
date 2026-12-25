$ErrorActionPreference = 'Stop'

$projectFile = Join-Path $PSScriptRoot 'MYBOOK.csproj'
$publishDirectory = Join-Path $PSScriptRoot 'Build\Publish'
$stagingDirectory = Join-Path $PSScriptRoot 'Build\Publish-Staging'
$publishProfile = 'win-x64'

if (Test-Path -LiteralPath $stagingDirectory) {
    Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
}

& dotnet publish $projectFile --configuration Release "-p:PublishProfile=$publishProfile"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

$stagingExecutablePath = Join-Path $stagingDirectory 'MYBOOK.exe'
if (-not (Test-Path -LiteralPath $stagingExecutablePath -PathType Leaf)) {
    throw "Publish did not create the required executable: $stagingExecutablePath"
}

$stagingEntries = @(
    Get-ChildItem -LiteralPath $stagingDirectory -Force
)
if ($stagingEntries.Count -ne 1 -or
    $stagingEntries[0].PSIsContainer -or
    $stagingEntries[0].Name -ne 'MYBOOK.exe') {
    $entryNames = $stagingEntries |
        ForEach-Object { $_.Name } |
        Sort-Object
    throw "Single-file publish must contain only MYBOOK.exe. Found: $($entryNames -join ', ')"
}

$activeInstances = @(
    Get-CimInstance Win32_Process -Filter "Name = 'MYBOOK.exe'" |
        Where-Object {
            [string]::Equals(
                $_.ExecutablePath,
                (Join-Path $publishDirectory 'MYBOOK.exe'),
                [StringComparison]::OrdinalIgnoreCase)
        }
)
if ($activeInstances.Count -gt 0) {
    $processIds = $activeInstances |
        ForEach-Object { $_.ProcessId }
    throw "The existing Build\Publish executable is in use by MYBOOK process(es): $($processIds -join ', '). The verified single-file executable is staged at $stagingExecutablePath. Close those instances and run Publish.ps1 again to replace Build\Publish."
}

if (Test-Path -LiteralPath $publishDirectory) {
    Remove-Item -LiteralPath $publishDirectory -Recurse -Force
}

Move-Item -LiteralPath $stagingDirectory -Destination $publishDirectory

$executablePath = Join-Path $publishDirectory 'MYBOOK.exe'
$publishEntries = @(
    Get-ChildItem -LiteralPath $publishDirectory -Force
)
if ($publishEntries.Count -ne 1 -or
    $publishEntries[0].PSIsContainer -or
    $publishEntries[0].Name -ne 'MYBOOK.exe') {
    throw "Committed single-file publish directory contains unexpected entries."
}

$associationRepair = Start-Process -FilePath $executablePath -ArgumentList '--repair-user-association-paths' -Wait -PassThru
if ($associationRepair.ExitCode -ne 0) {
    throw "MYBOOK could not repair the current-user file association paths. Exit code: $($associationRepair.ExitCode)"
}

$executable = Get-Item -LiteralPath $executablePath
$sizeMegabytes = [Math]::Round(
    $executable.Length / 1MB,
    1)

Write-Host "MYBOOK single-file publish completed: $publishDirectory"
Write-Host "Executable: $executablePath"
Write-Host "Executable size: $sizeMegabytes MB"
Write-Host "Registered MYBOOK file commands now point to this executable."
Write-Host "Microsoft Edge WebView2 Runtime must be installed separately."
