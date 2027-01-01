param([Parameter(Mandatory=$true)][string]$Path)
$ErrorActionPreference='Stop'
$dir=(Resolve-Path -LiteralPath $Path).Path
$manifest=Get-Content -LiteralPath (Join-Path $dir 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$files=@($manifest.files.PSObject.Properties)
$actual=@(Get-ChildItem -LiteralPath $dir -File -Recurse -Force)
if($actual.Count -ne ($files.Count+1)){throw "Unexpected file count $($actual.Count)"}
foreach($entry in $files){
    $file=[IO.Path]::GetFullPath((Join-Path $dir $entry.Name))
    if(!$file.StartsWith($dir+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Invalid path'}
    $item=Get-Item -LiteralPath $file
    if($item.Length -ne $entry.Value.bytes -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $entry.Value.sha256){throw "Mismatch $($entry.Name)"}
}
if($manifest.files.'Skydive Setup.exe'.sha256 -ne $manifest.installer_sha256){throw 'Invalid installer manifest'}
if(!$manifest.files.'Sky Offline.msi'.sha256){throw 'Missing offline MSI'}
Write-Output ("Verified {0} files. Installer SHA-256 {1}" -f $files.Count,$manifest.installer_sha256)
