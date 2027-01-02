[CmdletBinding()]
param(
    [ValidatePattern('^[0-9A-Za-z][0-9A-Za-z._-]{0,50}$')][string]$OutputName='3.5.11',
    [string]$Models,
    [string]$Wix,
    [string]$WebviewSetup,
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe')
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
if(!$Models){$Models=Join-Path $root 'Models'}
if(!$Wix){$Wix=Join-Path $root 'work\tools\wix-4.0.6\wix.exe'}
if(!(Test-Path -LiteralPath $Wix)){
    dotnet tool install wix --version 4.0.6 --tool-path (Split-Path -Parent $Wix)
    if($LASTEXITCODE -ne 0){throw 'Install the WiX 4.0.6 .NET tool and pass -Wix.'}
}
$Wix=(Resolve-Path -LiteralPath $Wix).Path
if(!$WebviewSetup){$WebviewSetup=Join-Path $root 'work\MicrosoftEdgeWebview2Setup.exe'}
$version='3.5.11'
function Get-SkyDigest([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Confirm-SkyExit([string]$Task) {
    if ($LASTEXITCODE -ne 0) {throw "$Task failed ($LASTEXITCODE)"}
}
function Save-SkyJson($Data,[string]$Path){
    [IO.File]::WriteAllText($Path,($Data | ConvertTo-Json -Depth 9),[Text.UTF8Encoding]::new($false))
}
$dest=Join-Path $root "dist\$OutputName"
if (Test-Path -LiteralPath $dest) {throw 'Output already exists. Choose a new -OutputName to keep earlier builds intact.'}
$Models=(Resolve-Path -LiteralPath $Models).Path
$Compiler=(Resolve-Path -LiteralPath $Compiler).Path
$WebviewSetup=(Resolve-Path -LiteralPath $WebviewSetup).Path
$stage=Join-Path $root ("work\stage35-"+[Guid]::NewGuid().ToString('N').Substring(0,10))
New-Item -ItemType Directory -Path $stage | Out-Null
Push-Location -LiteralPath $root
try {
    $dirty=git status --porcelain -- Skydive installer release
    Confirm-SkyExit 'status'
    if($dirty){throw 'Commit changes in Skydive, installer and release before building.'}
    $commit=git rev-parse HEAD
    Confirm-SkyExit 'revision'
    $zip=Join-Path $stage 'source.zip'
    git archive --format=zip "--output=$zip" $commit Skydive installer release
    Confirm-SkyExit 'archive'
    Expand-Archive -LiteralPath $zip -DestinationPath $stage -Force
    $baseline=Get-Content -LiteralPath (Join-Path $stage 'release\baseline-3.2.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if((dotnet --version) -ne $baseline.sdk){throw "Use SDK $($baseline.sdk)"}
    $webviewHash=Get-SkyDigest $WebviewSetup
    if($webviewHash -ne '8d44f412d5e751fa5b8c894c4454897f575a9be2872d6a50a50df41bf9639309'){throw 'Unexpected WebView2 bootstrapper hash'}
    if((Get-AuthenticodeSignature -LiteralPath $WebviewSetup).Status -ne 'Valid'){throw 'WebView2 bootstrapper signature is not valid'}
    New-Item -ItemType Directory -Path (Join-Path $stage 'work') | Out-Null
    Copy-Item -LiteralPath $WebviewSetup -Destination (Join-Path $stage 'work\MicrosoftEdgeWebview2Setup.exe')
    $project=Join-Path $stage 'Skydive\Skydive.csproj'
    [xml]$xml=Get-Content -LiteralPath $project -Raw
    if($xml.Project.PropertyGroup.Version -ne $version -or !(Select-String -Quiet -SimpleMatch "AppVersion=$version" -LiteralPath (Join-Path $stage 'installer\Skydive.iss'))){throw 'Version mismatch'}
    $output=Join-Path $stage "dist\$version"
    $app=Join-Path $output 'app'
    dotnet restore $project --locked-mode -p:NuGetAudit=false -v:q
    Confirm-SkyExit 'restore'
    dotnet publish $project -c Release -m:2 -p:BuildInParallel=false --no-restore -r win-x64 --self-contained true -p:DebugType=None -p:Deterministic=true -p:EnableSourceControlManagerQueries=false -p:IncludeSourceRevisionInInformationalVersion=false "-p:PathMap=$stage=/_/" -o $app -v:q
    Confirm-SkyExit 'publish'
    $exe=Join-Path $app 'Skydive.exe'
    if((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -notlike "$version*"){throw 'Published version mismatch'}
    if(Get-ChildItem -LiteralPath $app -Recurse -File | Where-Object {$_.Name -match '\.(pdb|wav|sky|tmp|key|log|pfx|pem|db)$|settings\.json|^\.env' -or ($_.Extension -eq '.onnx' -and $_.Name -ne 'intent.onnx')}){throw 'Unexpected local data in app'}
    $modelManifest=[ordered]@{}
    foreach($property in $baseline.files.PSObject.Properties){
        if($property.Name -like 'Models/*'){
            $name=Split-Path -Leaf $property.Name
            $path=Join-Path $Models $name
        }elseif($property.Name -like 'Skydive/Assets/intent.*'){
            $name=Split-Path -Leaf $property.Name
            $path=Join-Path $app "Assets\$name"
        }else{continue}
        if((Get-SkyDigest $path) -ne $property.Value.sha256){throw "Model mismatch $name"}
        $modelManifest[$property.Name]=$property.Value
    }
    if($modelManifest.Count -lt 7){throw 'Missing model entries'}
    # The offline installer includes only the four verified voice assets.
    $localModels=Join-Path $app 'Models'
    New-Item -ItemType Directory -Path $localModels | Out-Null
    foreach($key in $modelManifest.Keys){
        if($key -like 'Models/*'){
            $file=Split-Path $key -Leaf
            Copy-Item -LiteralPath (Join-Path $Models $file) -Destination $localModels
            if((Get-SkyDigest (Join-Path $localModels $file)) -ne $modelManifest[$key].sha256){throw 'Portable model mismatch'}
        }
    }
    # Include the signed local CPU runtime; an installed GPU build takes priority.
    & (Join-Path $stage 'release\include-runtime.ps1') -App $app
    $payload=[ordered]@{}
    foreach($part in Get-ChildItem -LiteralPath $app -File -Recurse){
        if($part.Extension -eq '.pdb'){continue}
        $payload[$part.FullName.Substring($app.Length+1).Replace('\','/')]=Get-SkyDigest $part.FullName
    }
    Save-SkyJson $payload (Join-Path $app 'payload.json')
    & $Compiler '/Q'  (Join-Path $stage 'installer\Skydive.iss')
    Confirm-SkyExit 'Inno Setup'
    $installer=Join-Path $output 'Skydive Setup.exe'
    $msi=Join-Path $output 'Sky Offline.msi'
    python -X utf8 (Join-Path $stage 'release\package-msi.py') $app $msi $version $Wix
    Confirm-SkyExit 'Offline MSI'
    # Keep trial isolation out of the installed payload.
    Set-Content -LiteralPath (Join-Path $app 'trial.flag') -Value $version -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $output 'Try Sky.cmd') -Encoding ASCII -Value @('@echo off','start "" "%~dp0app\Skydive.exe" --trial')
    Copy-Item -LiteralPath (Join-Path $stage 'installer\guide.txt') -Destination $output
    $ext=Join-Path $app 'SkyLink'
    $mv3=Get-Content -LiteralPath (Join-Path $ext 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if($mv3.version -ne $version -or $mv3.manifest_version -ne 3 -or $mv3.host_permissions){throw 'Unexpected Sky Link manifest'}
    [System.IO.Compression.ZipFile]::CreateFromDirectory($ext,(Join-Path $output 'Sky Link.zip'))
    $tmp=Join-Path $stage 'smoke outside app'
    New-Item -ItemType Directory -Path $tmp | Out-Null
    $qa=Start-Process -FilePath $exe -WorkingDirectory $tmp -ArgumentList @('--test',('"'+$localModels+'"'),('"'+$tmp+'"'),'smoke33') -WindowStyle Hidden -PassThru
    if(!$qa.WaitForExit(60000)){$qa.Kill();throw 'Smoke timed out'}
    $test=Join-Path $tmp 'tests.txt'
    if($qa.ExitCode -ne 0 -or !(Select-String -LiteralPath $test -Quiet -SimpleMatch 'ALL PASS')){throw "Smoke failed. See $test"}
    Copy-Item -LiteralPath $test -Destination (Join-Path $output 'smoke.txt')
    Save-SkyJson ([ordered]@{schema=1;version=$version;required=$modelManifest}) (Join-Path $output 'models.json')
    $files=[ordered]@{}
    foreach($item in Get-ChildItem -LiteralPath $output -Recurse -File | Sort-Object FullName){
        $key=$item.FullName.Substring($output.Length+1).Replace('\','/')
        $files[$key]=[ordered]@{bytes=$item.Length;sha256=(Get-SkyDigest $item.FullName)}
    }
    $manifest=[ordered]@{
        schema=1;version=$version;commit=$commit;rid='win-x64';sdk=$baseline.sdk
        compiler=(Get-Item -LiteralPath $Compiler).VersionInfo.FileVersion;bootstrapper_sha256=$webviewHash
        signed=$false;installer_sha256=(Get-SkyDigest $installer);files=$files
    }
    Save-SkyJson $manifest (Join-Path $output 'manifest.json')
    Copy-Item -LiteralPath $output -Destination $dest -Recurse
    & (Join-Path $PSScriptRoot 'verify.ps1') -Path $dest
    Write-Output "Built $dest at $commit"
}finally{Pop-Location}
