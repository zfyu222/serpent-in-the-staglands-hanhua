param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$Translation,
    [string]$Managed
)

$ErrorActionPreference = 'Stop'
if (-not $Managed) {
    $Managed = Join-Path (Split-Path $PSScriptRoot -Parent) 'Game/Serpent in the Staglands_Data/Managed'
}
$Managed = (Resolve-Path -LiteralPath $Managed).Path
$Translation = (Resolve-Path -LiteralPath $Translation).Path
$Destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if (Test-Path -LiteralPath $Destination) {
    throw 'Use a fresh output directory.'
}
$sdk = dotnet --list-sdks | Where-Object { $_ -match '^8\.0\.' } | Select-Object -Last 1
if ($sdk -notmatch '^([^ ]+) \[(.+)\]$') {
    throw 'The .NET 8 SDK is required.'
}
$compiler = Join-Path (Join-Path $Matches[2] $Matches[1]) 'Roslyn/bincore/csc.dll'
$build = Join-Path ([System.IO.Path]::GetTempPath()) ('staglands-labels-' + [Guid]::NewGuid())
$patcher = Join-Path $build 'bin'
$intermediate = Join-Path $build 'obj'
dotnet build (Join-Path $PSScriptRoot 'PatchLabels.csproj') --output $patcher `
    "-p:BaseIntermediateOutputPath=$intermediate/" --nologo
if ($LASTEXITCODE) { throw 'Font patcher build failed.' }

New-Item -ItemType Directory -Path $Destination | Out-Null
$helper = Join-Path $Destination 'Staglands.ChineseLabels.dll'
dotnet $compiler /nologo /target:library /nostdlib /noconfig "/out:$helper" `
    "/reference:$Managed/mscorlib.dll" "/reference:$Managed/System.dll" `
    "/reference:$Managed/UnityEngine.dll" "/reference:$Managed/Assembly-CSharp.dll" `
    (Join-Path $PSScriptRoot 'ChineseLabels.cs')
if ($LASTEXITCODE) { throw 'Unity 5 font helper build failed.' }
dotnet (Join-Path $patcher 'PatchLabels.dll') (Join-Path $Managed 'Assembly-CSharp.dll') `
    $helper (Join-Path $Destination 'Assembly-CSharp.dll')
if ($LASTEXITCODE) { throw 'Font patch or IL verification failed.' }
python -c "import csv, sys; from pathlib import Path; rows = csv.reader(open(sys.argv[1], encoding='utf-8-sig', newline='')); chars = sorted({c for row in rows for c in row[0] if 127 < ord(c) <= 65535 and c.isprintable()}); Path(sys.argv[2]).write_text(''.join(chars), encoding='utf-8')" `
    $Translation (Join-Path $Destination 'Staglands.Charset.txt')
if ($LASTEXITCODE) { throw 'Could not generate the Toolkit font character set.' }

$files = @('Assembly-CSharp.dll', 'Staglands.ChineseLabels.dll', 'Staglands.Charset.txt') | ForEach-Object {
    $originalHash = $null
    if ($_ -eq 'Assembly-CSharp.dll') {
        $originalHash = (Get-FileHash -LiteralPath (Join-Path $Managed $_) -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    @{
        path = $_
        original_sha256 = $originalHash
        sha256 = (Get-FileHash -LiteralPath (Join-Path $Destination $_) -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}
@{
    translation_sha256 = (Get-FileHash -LiteralPath $Translation -Algorithm SHA256).Hash.ToLowerInvariant()
    files = @($files)
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Destination 'LABEL_BUILD.json') -Encoding utf8
