$ErrorActionPreference = 'Stop'

$projectFile = Join-Path $PSScriptRoot 'MYBOOK.csproj'
$publishDirectory = Join-Path $PSScriptRoot 'Build\Publish'
$publishProfile = 'win-x64'

& dotnet publish $projectFile --configuration Release "-p:PublishProfile=$publishProfile"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

$executablePath = Join-Path $publishDirectory 'MYBOOK.exe'
if (-not (Test-Path -LiteralPath $executablePath -PathType Leaf)) {
    throw "Publish did not create the executable: $executablePath"
}

Write-Host "MYBOOK publish completed: $publishDirectory"
