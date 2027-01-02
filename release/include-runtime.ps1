[CmdletBinding()]
param([Parameter(Mandatory)][string]$App,[string]$From=(Join-Path $env:LOCALAPPDATA 'Programs\Ollama'))
$ErrorActionPreference='Stop'
$cpu=Join-Path $From 'lib\ollama'
$exe=Join-Path $From 'ollama.exe'
$signature=Get-AuthenticodeSignature -LiteralPath $exe
if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Ollama Inc'){throw 'Expected a signed Ollama Windows distribution.'}
$runtime=Join-Path $App 'Runtime'
$dest=Join-Path $runtime 'lib\ollama'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
$allowed=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'cpu-runtime.json') | ConvertFrom-Json
foreach($file in $allowed.PSObject.Properties){
    $path=Join-Path $From $file.Name
    if((Get-FileHash -LiteralPath $path).Hash -ne $file.Value){throw "Unexpected Ollama runtime file $($file.Name)"}
    Copy-Item -LiteralPath $path -Destination (Join-Path $runtime $file.Name)
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Ollama-LICENSE.txt') -Destination $runtime
