param([switch]$Publish, [switch]$Package)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$cache=Join-Path (Get-Location) 'work'
$env:TEMP=$env:TMP=Join-Path $cache 'tmp'
[void][System.IO.Directory]::CreateDirectory($env:TEMP)
$env:NUGET_PACKAGES=Join-Path $cache 'nuget'
$env:NUGET_HTTP_CACHE_PATH=Join-Path $cache 'nuget-http'
$env:NUGET_SCRATCH=Join-Path $cache 'nuget-tmp'
$env:NUGET_PLUGINS_CACHE_PATH=Join-Path $cache 'nuget-plugins'
$env:DOTNET_CLI_HOME=Join-Path $cache 'dotnethome'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
$env:DOTNET_NOLOGO='1'
$dotnet=if (Test-Path "$cache\sdk\dotnet.exe") { "$cache\sdk\dotnet.exe" } else { 'dotnet' }
$target=Join-Path (Get-Location) 'dist/EasyChatShare'
if($Package) {
    # Never package an installation that may hold user exports or WebView2 state.
    $Publish=$true
    $target=Join-Path $cache ("package/"+[guid]::NewGuid().ToString('N')+"/EasyChatShare")
}
if($Publish) {
    & $dotnet publish app/EasyChatShare.csproj -c Release --self-contained -o $target
} else {
    & $dotnet build app/EasyChatShare.csproj -c Release
}
if($LASTEXITCODE){throw 'Build failed'}
if($Publish) {
    $assets=Get-Content -Raw -Encoding UTF8 app/obj/project.assets.json | ConvertFrom-Json
    $packages=$assets.libraries.PSObject.Properties.Name | Where-Object {$_ -like 'Microsoft.Web.WebView2/*'}
    $framework=$assets.project.frameworks.PSObject.Properties.Value
    $runtime=$framework.downloadDependencies | Where-Object {$_.name -match '^Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.win-x64$'}
    $packages=@($packages)+@($runtime | ForEach-Object { $_.name+'/'+$_.version.TrimStart('[').Split(',')[0] })
    foreach($dependency in $packages) {
        $dst=New-Item -ItemType Directory -Force -Path ($target+"/licenses/"+$dependency.Split('/')[0])
        Get-ChildItem -LiteralPath (Join-Path $env:NUGET_PACKAGES $dependency) -File |
            Where-Object Name -Match '^(LICENSE|NOTICE|THIRD-PARTY-NOTICES)(\.txt)?$' | Copy-Item -Destination $dst.FullName
    }
    Copy-Item -LiteralPath README.md -Destination $target
    foreach ($doc in 'LICENSE','THIRD-PARTY-NOTICES.md') {
        if(Test-Path -LiteralPath $doc){ Copy-Item -LiteralPath $doc -Destination $target }
    }
    [void][System.IO.Directory]::CreateDirectory("$target/docs")
    Copy-Item -LiteralPath 'docs/example.png' -Destination "$target/docs"
}
if($Package) {
    $version=([xml](Get-Content -Raw -Encoding UTF8 app/EasyChatShare.csproj)).Project.PropertyGroup.Version
    $name="EasyChatShare-v$version-win-x64.zip"
    $zip=Join-Path (Split-Path -Parent $target) $name
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($target,$zip,'Optimal',$true)
    $hash=(Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$zip.sha256" -Value "$hash  $name" -Encoding ASCII
    Write-Output $zip
}

