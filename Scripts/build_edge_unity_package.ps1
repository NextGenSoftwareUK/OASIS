[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [ValidateSet('SqliteMvp', 'HoloEnabled')]
    [string]$Profile = 'SqliteMvp',
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot 'artifacts\unity'
}
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts'))
if (-not $outputRoot.StartsWith($artifactsRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Unity package output must be inside '$artifactsRoot'."
}

$packageName = 'com.nextgensoftware.oasis.edge'
$packageSource = Join-Path $repoRoot "UnityPackages\$packageName"
# Native import settings are shipping source, not optional generated metadata. Without these
# files a clean checkout generated DefaultImporter metadata and included Windows DLLs in Android.
$nativeMetadata = @(
    'Runtime/Plugins/x86/e_sqlite3.dll.meta',
    'Runtime/Plugins/x86_64/e_sqlite3.dll.meta',
    'Runtime/Plugins/Android/libs/arm64-v8a/libe_sqlite3.so.meta',
    'Runtime/Plugins/Android/libs/armeabi-v7a/libe_sqlite3.so.meta',
    'Runtime/Plugins/Android/libs/x86/libe_sqlite3.so.meta',
    'Runtime/Plugins/Android/libs/x86_64/libe_sqlite3.so.meta'
)
foreach ($metadata in $nativeMetadata) {
    $metadataPath = Join-Path $packageSource $metadata
    if (-not (Test-Path -LiteralPath $metadataPath -PathType Leaf) -or
        (Get-Content -LiteralPath $metadataPath -Raw) -notmatch '(?m)^PluginImporter:') {
        throw "Required native Unity plugin import settings are missing or invalid: $metadataPath"
    }
}
$packageRoot = Join-Path $outputRoot $packageName
if (Test-Path -LiteralPath $packageRoot) { Remove-Item -LiteralPath $packageRoot -Recurse -Force }
New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repoRoot "UnityPackages\$packageName") -Destination $outputRoot -Recurse -Force
Get-ChildItem -LiteralPath $packageRoot -Directory -Recurse | Sort-Object FullName -Descending | ForEach-Object {
    if (@(Get-ChildItem -LiteralPath $_.FullName -Force).Count -eq 0) { Remove-Item -LiteralPath $_.FullName }
}

$endpointProject = Join-Path $repoRoot 'OASIS Omniverse\OGEngineClient\Edge\NextGenSoftware.OGEngine.Client.Edge.csproj'
& dotnet build $endpointProject --configuration $Configuration --framework netstandard2.1 --nologo
if ($LASTEXITCODE -ne 0) { throw "OGEngineClient Edge build failed with exit code $LASTEXITCODE." }

$buildOutput = Join-Path (Split-Path $endpointProject -Parent) "bin\$Configuration\netstandard2.1"
$depsPath = Join-Path $buildOutput 'NextGenSoftware.OGEngine.Client.Edge.deps.json'
if (-not (Test-Path -LiteralPath $depsPath)) { throw "Edge dependency manifest is missing: $depsPath" }
$deps = Get-Content -LiteralPath $depsPath -Raw | ConvertFrom-Json
$forbidden = @('NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.Common', 'Microsoft.Data.SqlClient', 'MailKit', 'NBitcoin', 'AutoMapper')
$libraryNames = @($deps.libraries.PSObject.Properties.Name | ForEach-Object { ($_ -split '/')[0] })
$leaked = @($forbidden | Where-Object { $libraryNames -contains $_ })
if ($leaked.Count -ne 0) { throw "Server/full-runtime dependencies leaked into Unity Edge: $($leaked -join ', ')." }

$managedRoot = Join-Path $packageRoot 'Runtime\Plugins\Managed'
New-Item -ItemType Directory -Path $managedRoot -Force | Out-Null
$nativeEndpointOutput = Join-Path $repoRoot "Native EndPoint\NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge\bin\$Configuration\netstandard2.1"
Get-ChildItem -LiteralPath $nativeEndpointOutput -Filter '*.dll' -File | Copy-Item -Destination $managedRoot -Force
Get-ChildItem -LiteralPath $buildOutput -Filter '*.dll' -File | Copy-Item -Destination $managedRoot -Force

# Offline messaging and nearby (Bluetooth/LAN/mesh) sync. Their other dependencies already ship with the Edge runtime.
$messagingProject = Join-Path $repoRoot 'OASIS Architecture\NextGenSoftware.OASIS.Edge.Messaging\NextGenSoftware.OASIS.Edge.Messaging.csproj'
& dotnet build $messagingProject --configuration $Configuration --framework netstandard2.1 --nologo
if ($LASTEXITCODE -ne 0) { throw "OASIS Edge Messaging build failed with exit code $LASTEXITCODE." }
$messagingOutput = Join-Path (Split-Path $messagingProject -Parent) "bin\$Configuration\netstandard2.1"
foreach ($assembly in @('NextGenSoftware.OASIS.Edge.Messaging.dll', 'NextGenSoftware.OASIS.Edge.NearbySync.dll')) {
    Copy-Item -LiteralPath (Join-Path $messagingOutput $assembly) -Destination $managedRoot -Force
}

# Unity Mono does not implement ECDsa.Create(ECCurve). Keep the portable signer with NearbySync.
$nearbyOutput = Join-Path $repoRoot "OASIS Architecture/NextGenSoftware.OASIS.Edge.NearbySync/bin/$Configuration/netstandard2.1"
Copy-Item -LiteralPath (Join-Path $nearbyOutput 'BouncyCastle.Cryptography.dll') -Destination $managedRoot -Force
Copy-Item -LiteralPath (Join-Path $nearbyOutput 'BouncyCastle-LICENSE.md') -Destination $packageRoot -Force

if ($Profile -eq 'HoloEnabled') {
    $holoProject = Join-Path $repoRoot 'Providers\Network\NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity\NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity.csproj'
    & dotnet build $holoProject --configuration $Configuration --framework netstandard2.1 --nologo
    if ($LASTEXITCODE -ne 0) { throw "HoloOASIS.Unity build failed with exit code $LASTEXITCODE." }
    # The provider build remains a release gate, but its full-Core assembly graph is deliberately
    # not copied into the mobile package. The JNI service contract lives in Edge Runtime; the
    # lightweight Holo Edge repository is the sole permitted owner of mobile Holo persistence.

    $holoEdgeProject = Join-Path $repoRoot 'Providers\Network\NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge\NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge.csproj'
    & dotnet build $holoEdgeProject --configuration $Configuration --framework netstandard2.1 --nologo
    if ($LASTEXITCODE -ne 0) { throw "HoloOASIS.Edge build failed with exit code $LASTEXITCODE." }
    $holoEdgeOutput = Join-Path (Split-Path $holoEdgeProject -Parent) "bin\$Configuration\netstandard2.1"
    $holoNetAssembly = Join-Path $holoEdgeOutput 'NextGenSoftware.Holochain.HoloNET.Client.dll'
    if (-not (Test-Path -LiteralPath $holoNetAssembly -PathType Leaf)) {
        throw 'The lightweight HoloNET assembly is missing from the Holo Edge dependency closure.'
    }
    if ((Get-Item -LiteralPath $holoNetAssembly).Length -gt 2MB) {
        throw 'The HoloNET mobile assembly exceeds 2 MiB; embedded desktop conductor resources leaked into the lightweight build.'
    }
    foreach ($forbiddenHoloArtifact in @('holochain_serialisation_wrapper.dll', 'Sodium.Core.dll', 'hc.exe', 'holochain.exe')) {
        if (Test-Path -LiteralPath (Join-Path $holoEdgeOutput $forbiddenHoloArtifact)) {
            throw "Platform-specific HoloNET artifact leaked into the mobile closure: $forbiddenHoloArtifact"
        }
    }
    # Unity supplies the .NET Standard reference facade assemblies itself. Copying NuGet's
    # compatibility facades creates duplicate assembly identities (CS1703), so package only
    # application/library assets plus the System.* compatibility libraries already owned by
    # the base Edge closure.
    $unityFrameworkFacades = @(
        'Microsoft.CSharp.dll', 'System.Collections.Concurrent.dll', 'System.Dynamic.Runtime.dll',
        'System.IO.FileSystem.Primitives.dll', 'System.Linq.dll', 'System.Linq.Expressions.dll',
        'System.ObjectModel.dll', 'System.Reflection.Emit.ILGeneration.dll',
        'System.Runtime.InteropServices.RuntimeInformation.dll', 'System.Text.RegularExpressions.dll',
        'System.Threading.dll'
    )
    Get-ChildItem -LiteralPath $holoEdgeOutput -Filter '*.dll' -File |
        Where-Object { $unityFrameworkFacades -notcontains $_.Name -and $_.Name -ne 'YamlDotNet.dll' } |
        Copy-Item -Destination $managedRoot -Force

    # The upstream HoloNET pin still restores unused YamlDotNet (GHSA-r5w3-c3gf-w53h).
    # Inspect metadata without executing the mobile assemblies. Fail on a new dependency.
    foreach ($assembly in Get-ChildItem -LiteralPath $managedRoot -File -Filter '*.dll') {
        if ($assembly.Name -eq 'YamlDotNet.dll') { throw 'Unexpected YAML runtime in the mobile package.' }
        $reader = [System.Reflection.PortableExecutable.PEReader]::new($assembly.OpenRead())
        try {
            $metadata = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($reader)
            foreach ($handle in $metadata.AssemblyReferences) {
                if ($metadata.GetString($metadata.GetAssemblyReference($handle).Name) -eq 'YamlDotNet') {
                    throw "$($assembly.Name) requires YamlDotNet. Update the HoloNET pin before packaging."
                }
            }
        } finally { $reader.Dispose() }
    }

    $linkerPath = Join-Path $packageRoot 'Runtime\link.xml'
    [xml]$linker = Get-Content -LiteralPath $linkerPath -Raw
    foreach ($assemblyName in @(
            'NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge',
            'NextGenSoftware.Holochain.HoloNET.Client',
            'Chaos.NaCl', 'MessagePack', 'MessagePack.Annotations')) {
        $assembly = $linker.CreateElement('assembly')
        $assembly.SetAttribute('fullname', $assemblyName)
        $assembly.SetAttribute('preserve', 'all')
        [void]$linker.linker.AppendChild($assembly)
    }
    $linker.Save($linkerPath)

    $holoAndroidPackage = Join-Path $repoRoot 'artifacts\holochain-android-runtime\package'
    $holoAndroidManifestPath = Join-Path $holoAndroidPackage 'build-manifest.json'
    if (-not (Test-Path -LiteralPath $holoAndroidManifestPath -PathType Leaf)) {
        throw 'The provenance-verified Holochain Android runtime is missing. Run Scripts/build_holochain_android_runtime.ps1.'
    }
    $holoAndroidManifest = Get-Content -LiteralPath $holoAndroidManifestPath -Raw | ConvertFrom-Json
    if ($holoAndroidManifest.holochainCompatibility -ne '0.7' -or $holoAndroidManifest.androidAbi -ne 'arm64-v8a') {
        throw 'The HoloEnabled profile requires the pinned Holochain 0.7 ARM64 Android runtime.'
    }
    foreach ($artifact in $holoAndroidManifest.artifacts) {
        $source = Join-Path $holoAndroidPackage ([string]$artifact.name).Replace('/', '\')
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
            throw "Holochain Android artifact is missing: '$source'."
        }
        $actualHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
        if ($actualHash -ne $artifact.sha256 -or (Get-Item -LiteralPath $source).Length -ne $artifact.bytes) {
            throw "Holochain Android artifact does not match its build manifest: '$source'."
        }
        $destination = Join-Path $packageRoot "Runtime\Plugins\Android\Holochain\$($artifact.name)"
        New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force | Out-Null
        Copy-Item -LiteralPath $source -Destination $destination -Force
    }
    Copy-Item -LiteralPath $holoAndroidManifestPath `
        -Destination (Join-Path $packageRoot 'Runtime\Plugins\Android\Holochain\build-manifest.json') -Force

    # iOS: in-process conductor (HolochainConductor.xcframework, wasmi interpreter) plus the Swift C-ABI bridge.
    # Optional so Android-only packages still build; the build guard fails an iOS player build without it.
    $holoIosPackage = Join-Path $repoRoot 'artifacts\holochain-ios-runtime'
    $holoIosManifestPath = Join-Path $holoIosPackage 'build-manifest.json'
    if (Test-Path -LiteralPath $holoIosManifestPath -PathType Leaf) {
        $holoIosManifest = Get-Content -LiteralPath $holoIosManifestPath -Raw | ConvertFrom-Json
        if ($holoIosManifest.holochainCompatibility -ne '0.7') {
            throw 'The HoloEnabled profile requires the Holochain 0.7 iOS conductor.'
        }
        $iosPluginRoot = Join-Path $packageRoot 'Runtime\Plugins\iOS\Holochain'
        New-Item -ItemType Directory -Path $iosPluginRoot -Force | Out-Null
        foreach ($iosArtifact in @(
                @{ Name = 'HolochainConductor.xcframework.zip'; Sha = $holoIosManifest.xcframeworkSha256 },
                @{ Name = 'HolochainConductorSwift.zip'; Sha = $holoIosManifest.swiftBindingsSha256 })) {
            $source = Join-Path $holoIosPackage $iosArtifact.Name
            if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
                throw "Holochain iOS artifact is missing: '$source'. Run Scripts/fetch_holochain_ios_runtime.ps1."
            }
            if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne ([string]$iosArtifact.Sha).ToUpperInvariant()) {
                throw "Holochain iOS artifact does not match its build manifest: '$source'."
            }
            Expand-Archive -LiteralPath $source -DestinationPath $iosPluginRoot -Force
        }
        Copy-Item -LiteralPath $holoIosManifestPath -Destination (Join-Path $iosPluginRoot 'build-manifest.json') -Force
    }
    else {
        Write-Warning 'No Holochain iOS conductor in artifacts\holochain-ios-runtime; this package is Android-only for Holo.'
    }

    # Compile both managed bridges even on Android-only CI. The iOS player guard
    # separately requires the native framework before an iOS build can ship.
    $iosBridgeDestination = Join-Path $packageRoot 'Runtime\Holochain\UnityHolochainIosBridge.cs'
    New-Item -ItemType Directory -Path (Split-Path $iosBridgeDestination -Parent) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $packageRoot 'HoloEnabled~\UnityHolochainIosBridge.cs') `
        -Destination $iosBridgeDestination -Force

    $unityBridgeSource = Join-Path $packageRoot 'HoloEnabled~\UnityHolochainAndroidServiceBridge.cs'
    $unityBridgeDestination = Join-Path $packageRoot 'Runtime\Holochain\UnityHolochainAndroidServiceBridge.cs'
    New-Item -ItemType Directory -Path (Split-Path $unityBridgeDestination -Parent) -Force | Out-Null
    Copy-Item -LiteralPath $unityBridgeSource -Destination $unityBridgeDestination -Force
    $unityProviderSource = Join-Path $packageRoot 'HoloEnabled~\HoloEdgeUnityLocalProvider.cs'
    $unityProviderDestination = Join-Path $packageRoot 'Runtime\Holochain\HoloEdgeUnityLocalProvider.cs'
    Copy-Item -LiteralPath $unityProviderSource -Destination $unityProviderDestination -Force
    $buildGuardSource = Join-Path $packageRoot 'HoloEnabled~\UnityHolochainAndroidBuildGuard.cs'
    $buildGuardDestination = Join-Path $packageRoot 'Runtime\Holochain\Editor\UnityHolochainAndroidBuildGuard.cs'
    New-Item -ItemType Directory -Path (Split-Path $buildGuardDestination -Parent) -Force | Out-Null
    Copy-Item -LiteralPath $buildGuardSource -Destination $buildGuardDestination -Force

    # HoloEnabled~ is a source-template directory. Unity deliberately ignores folders whose
    # names end in '~', so retaining it in the generated package creates redundant files and
    # orphaned metadata. The selected sources now have their single authoritative package
    # locations under Runtime/Holochain.
    $holoTemplateRoot = Join-Path $packageRoot 'HoloEnabled~'
    Remove-Item -LiteralPath $holoTemplateRoot -Recurse -Force

    $happSource = Join-Path $repoRoot 'Providers\Network\NextGenSoftware.OASIS.API.Providers.HoloOASIS\OASIS_hAPP\oasis.happ'
    if (-not (Test-Path -LiteralPath $happSource -PathType Leaf)) {
        throw 'The HoloEnabled profile requires the provenance-verified oasis.happ artifact.'
    }
    $happDestination = Join-Path $packageRoot 'Runtime\Resources\OASIS\Holochain\oasis.happ.bytes'
    New-Item -ItemType Directory -Path (Split-Path $happDestination -Parent) -Force | Out-Null
    Copy-Item -LiteralPath $happSource -Destination $happDestination -Force
}

$nugetRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$sqliteVersion = '2.1.13'
$nativeInputs = @(
    @{ Source = "sqlitepclraw.lib.e_sqlite3\$sqliteVersion\runtimes\win-x86\native\e_sqlite3.dll"; Destination = 'Runtime\Plugins\x86\e_sqlite3.dll' },
    @{ Source = "sqlitepclraw.lib.e_sqlite3\$sqliteVersion\runtimes\win-x64\native\e_sqlite3.dll"; Destination = 'Runtime\Plugins\x86_64\e_sqlite3.dll' },
    @{ Source = "sqlitepclraw.lib.e_sqlite3\$sqliteVersion\runtimes\osx-x64\native\libe_sqlite3.dylib"; Destination = 'Runtime\Plugins\macOS\x86_64\libe_sqlite3.dylib' },
    @{ Source = "sqlitepclraw.lib.e_sqlite3\$sqliteVersion\runtimes\osx-arm64\native\libe_sqlite3.dylib"; Destination = 'Runtime\Plugins\macOS\arm64\libe_sqlite3.dylib' },
    @{ Source = "sqlitepclraw.lib.e_sqlite3\$sqliteVersion\runtimes\linux-x64\native\libe_sqlite3.so"; Destination = 'Runtime\Plugins\Linux\x86_64\libe_sqlite3.so' },
    @{ Source = "sqlitepclraw.lib.e_sqlite3.ios\$sqliteVersion\static\device\e_sqlite3.a"; Destination = 'Runtime\Plugins\iOS\device\libe_sqlite3.a' },
    @{ Source = "sqlitepclraw.lib.e_sqlite3.ios\$sqliteVersion\static\simulator\e_sqlite3.a"; Destination = 'Runtime\Plugins\iOS\simulator\libe_sqlite3.a' }
)
foreach ($input in $nativeInputs) {
    $source = Join-Path $nugetRoot $input.Source
    if (-not (Test-Path -LiteralPath $source)) { throw "Required Unity native SQLite artifact is missing: $source" }
    $destination = Join-Path $packageRoot $input.Destination
    New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force | Out-Null
    Copy-Item -LiteralPath $source -Destination $destination -Force
}

# The SQLitePCLRaw Android NuGet payload is a JNI-only zip with an .aar suffix,
# not an Android library. Import its four native libraries as architecture-bound
# Unity plugins so Gradle has exactly one owner for each packaged ABI.
$androidSource = Join-Path $nugetRoot "sqlitepclraw.lib.e_sqlite3.android\$sqliteVersion\lib\net6.0-android31.0\SQLitePCLRaw.lib.e_sqlite3.android.aar"
if (-not (Test-Path -LiteralPath $androidSource -PathType Leaf)) {
    throw "Required Unity Android SQLite artifact is missing: $androidSource"
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$androidArchive = [IO.Compression.ZipFile]::OpenRead($androidSource)
try {
    foreach ($abi in @('armeabi-v7a', 'arm64-v8a', 'x86', 'x86_64')) {
        $entry = $androidArchive.GetEntry("jni/$abi/libe_sqlite3.so")
        if ($null -eq $entry) { throw "SQLite Android payload is missing ABI '$abi'." }
        $destination = Join-Path $packageRoot "Runtime\Plugins\Android\libs\$abi\libe_sqlite3.so"
        New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force | Out-Null
        $inputStream = $entry.Open()
        $outputStream = [IO.File]::Create($destination)
        try { $inputStream.CopyTo($outputStream) }
        finally { $outputStream.Dispose(); $inputStream.Dispose() }
    }
}
finally { $androidArchive.Dispose() }

function Get-DeterministicUnityGuid {
    param([Parameter(Mandatory)][string]$RelativePath)
    $bytes = [Text.Encoding]::UTF8.GetBytes("$packageName/$($RelativePath.Replace('\', '/').ToLowerInvariant())")
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '').Substring(0, 32).ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Write-UnityMeta {
    param([Parameter(Mandatory)][string]$AssetPath, [Parameter(Mandatory)][string]$Importer)
    $relative = [IO.Path]::GetRelativePath($packageRoot, $AssetPath).Replace('\', '/')
    $guid = Get-DeterministicUnityGuid $relative
    $content = "fileFormatVersion: 2`nguid: $guid`n$Importer"
    [IO.File]::WriteAllText("$AssetPath.meta", $content.Replace("`n", [Environment]::NewLine),
        [Text.UTF8Encoding]::new($false))
}

$defaultImporter = "DefaultImporter:`n  externalObjects: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
$folderImporter = "folderAsset: yes`nDefaultImporter:`n  externalObjects: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
$monoImporter = "MonoImporter:`n  externalObjects: {}`n  serializedVersion: 2`n  defaultReferences: []`n  executionOrder: 0`n  icon: {instanceID: 0}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
$asmdefImporter = "AssemblyDefinitionImporter:`n  externalObjects: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
$managedPluginImporter = "PluginImporter:`n  externalObjects: {}`n  serializedVersion: 2`n  iconMap: {}`n  executionOrder: {}`n  defineConstraints: []`n  isPreloaded: 0`n  isOverridable: 1`n  isExplicitlyReferenced: 0`n  validateReferences: 1`n  platformData:`n  - first:`n      Any: `n    second:`n      enabled: 1`n      settings: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
$iosPluginImporter = "PluginImporter:`n  externalObjects: {}`n  serializedVersion: 2`n  iconMap: {}`n  executionOrder: {}`n  defineConstraints: []`n  isPreloaded: 0`n  isOverridable: 0`n  isExplicitlyReferenced: 0`n  validateReferences: 1`n  platformData:`n  - first:`n      Any: `n    second:`n      enabled: 0`n      settings: {}`n  - first:`n      iPhone: iOS`n    second:`n      enabled: 1`n      settings: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
$linuxPluginImporter = "PluginImporter:`n  externalObjects: {}`n  serializedVersion: 2`n  iconMap: {}`n  executionOrder: {}`n  defineConstraints: []`n  isPreloaded: 0`n  isOverridable: 0`n  isExplicitlyReferenced: 0`n  validateReferences: 1`n  platformData:`n  - first:`n      Any: `n    second:`n      enabled: 0`n      settings: {}`n  - first:`n      Standalone: Linux64`n    second:`n      enabled: 1`n      settings:`n        CPU: x86_64`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
$macPluginImporter = "PluginImporter:`n  externalObjects: {}`n  serializedVersion: 2`n  iconMap: {}`n  executionOrder: {}`n  defineConstraints: []`n  isPreloaded: 0`n  isOverridable: 0`n  isExplicitlyReferenced: 0`n  validateReferences: 1`n  platformData:`n  - first:`n      Any: `n    second:`n      enabled: 0`n      settings: {}`n  - first:`n      Editor: Editor`n    second:`n      enabled: 1`n      settings:`n        DefaultValueInitialized: true`n        OS: OSX`n  - first:`n      Standalone: OSXUniversal`n    second:`n      enabled: 1`n      settings:`n        CPU: AnyCPU`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"

$androidArchiveImporter = $iosPluginImporter.Replace('iPhone: iOS', 'Android: Android')

# UPM Asset Store submissions require committed metadata for every shipped asset. Generated assemblies receive
# deterministic GUIDs so rebuilding the package never breaks Unity references.
Get-ChildItem -LiteralPath $packageRoot -Directory -Recurse | ForEach-Object {
    # Unity imports an XCFramework as one plugin. Leave its slices and headers untouched.
    if ($_.FullName -match '\.xcframework[\\/]') { return }
    if (-not (Test-Path -LiteralPath "$($_.FullName).meta")) {
        if ($_.Extension -eq '.xcframework') { Write-UnityMeta $_.FullName $iosPluginImporter }
        else { Write-UnityMeta $_.FullName $folderImporter }
    }
}
Get-ChildItem -LiteralPath $packageRoot -File -Recurse | Where-Object { $_.Extension -ne '.meta' } | ForEach-Object {
    if (Test-Path -LiteralPath "$($_.FullName).meta") { return }
    $relative = [IO.Path]::GetRelativePath($packageRoot, $_.FullName).Replace('\', '/')
    if ($relative -match '\.xcframework/') { return }
    if ($relative.StartsWith('Runtime/Plugins/Android/', [StringComparison]::Ordinal) -and
        $_.Extension -in @('.aar', '.jar')) { Write-UnityMeta $_.FullName $androidArchiveImporter }
    elseif ($relative.StartsWith('Runtime/Plugins/Managed/', [StringComparison]::Ordinal) -and $_.Extension -eq '.dll') {
        Write-UnityMeta $_.FullName $managedPluginImporter
    }
    elseif ($relative.StartsWith('Runtime/Plugins/iOS/', [StringComparison]::Ordinal) -and
        $_.Extension -in @('.a', '.mm', '.swift')) { Write-UnityMeta $_.FullName $iosPluginImporter }
    elseif ($relative.StartsWith('Runtime/Plugins/Linux/', [StringComparison]::Ordinal) -and
        $_.Extension -eq '.so') { Write-UnityMeta $_.FullName $linuxPluginImporter }
    elseif ($relative.StartsWith('Runtime/Plugins/macOS/', [StringComparison]::Ordinal) -and
        $_.Extension -eq '.dylib') { Write-UnityMeta $_.FullName $macPluginImporter }
    elseif ($_.Extension -eq '.cs') { Write-UnityMeta $_.FullName $monoImporter }
    elseif ($_.Extension -eq '.asmdef') { Write-UnityMeta $_.FullName $asmdefImporter }
    else { Write-UnityMeta $_.FullName $defaultImporter }
}

$files = Get-ChildItem -LiteralPath $packageRoot -Recurse -File | Sort-Object FullName
$manifest = [ordered]@{
    schemaVersion = 1
    package = $packageName
    configuration = $Configuration
    profile = $Profile
    sourceCommit = (& git -C $repoRoot rev-parse HEAD).Trim()
    files = @($files | ForEach-Object {
        [ordered]@{
            path = $_.FullName.Substring($packageRoot.Length + 1).Replace('\', '/')
            sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
            bytes = $_.Length
        }
    })
}
$buildManifestPath = Join-Path $packageRoot 'build-manifest.json'
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $buildManifestPath -Encoding utf8
Write-UnityMeta $buildManifestPath $defaultImporter

# Tar records filesystem modification times. Normalize the generated tree so the same source/profile produces the
# same archive bytes and checksum on every host run; provenance must not depend on when packaging happened.
$archiveTimestamp = [DateTime]::SpecifyKind([DateTime]'2000-01-01T00:00:00', [DateTimeKind]::Utc)
Get-ChildItem -LiteralPath $packageRoot -Recurse -Force | ForEach-Object { $_.LastWriteTimeUtc = $archiveTimestamp }
(Get-Item -LiteralPath $packageRoot).LastWriteTimeUtc = $archiveTimestamp

$archive = Join-Path $outputRoot "$packageName.tgz"
if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
$tarArchive = Join-Path $outputRoot "$packageName.tar"
if (Test-Path -LiteralPath $tarArchive) { Remove-Item -LiteralPath $tarArchive -Force }
try {
    & tar -cf $tarArchive -C $outputRoot $packageName
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $tarArchive)) {
        throw 'Failed to create the Unity package tar archive.'
    }

    # The Holo-enabled package contains large AAR/native binaries that are already compressed.
    # Recompressing them with bsdtar's default gzip level exceeded GitHub's six-hour job limit.
    # A valid no-compression gzip stream preserves the UPM .tgz contract and deterministic bytes
    # while keeping packaging proportional to bytes copied instead of CPU-bound recompression.
    $tarInput = [IO.File]::OpenRead($tarArchive)
    $gzipOutput = [IO.File]::Create($archive)
    try {
        $gzip = [IO.Compression.GZipStream]::new(
            $gzipOutput, [IO.Compression.CompressionLevel]::NoCompression, $true)
        try { $tarInput.CopyTo($gzip) }
        finally { $gzip.Dispose() }
    }
    finally {
        $gzipOutput.Dispose()
        $tarInput.Dispose()
    }
}
finally {
    if (Test-Path -LiteralPath $tarArchive) { Remove-Item -LiteralPath $tarArchive -Force }
}
if (-not (Test-Path -LiteralPath $archive)) { throw 'Failed to create the Unity package archive.' }
# bsdtar writes the current Unix time into bytes 4-7 of the gzip header even when every tar entry has a normalized
# timestamp. Gzip defines zero as "timestamp unavailable"; canonicalize that header field without altering the tar
# payload or checksum so repeat builds are byte-for-byte reproducible.
$archiveBytes = [IO.File]::ReadAllBytes($archive)
if ($archiveBytes.Length -lt 10 -or $archiveBytes[0] -ne 0x1f -or $archiveBytes[1] -ne 0x8b) {
    throw 'The generated Unity package archive does not have a valid gzip header.'
}
for ($index = 4; $index -le 7; $index++) { $archiveBytes[$index] = 0 }
[IO.File]::WriteAllBytes($archive, $archiveBytes)
Write-Host "Unity Edge package created: $archive"
