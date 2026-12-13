param(
    [Parameter(Mandatory = $true)][string]$ModPath,
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [string]$SigningKey = "$env:USERPROFILE\.codex\keys\wod-update-signing.dpapi",
    [switch]$IncludeMusic,
    [switch]$FullRelease,
    [switch]$ManualOnly,
    [string]$UpdaterVersion = 'N/A',
    [string[]]$DeleteAfterUpdate = @()
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$modRoot = (Resolve-Path -LiteralPath $ModPath).Path.TrimEnd('\')
$outputRoot = [IO.Path]::GetFullPath($OutputPath).TrimEnd('\')
if ($outputRoot -eq $modRoot -or $outputRoot.StartsWith($modRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The publication directory must be outside the installed mod.'
}
if (Test-Path -LiteralPath (Join-Path $outputRoot 'version')) {
    throw 'Use a new, empty publication directory for each release.'
}
New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
$plain = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($SigningKey), $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
$rsa = New-Object Security.Cryptography.RSACryptoServiceProvider
$rsa.PersistKeyInCsp = $false
$rsa.FromXmlString([Text.Encoding]::UTF8.GetString($plain))
[Array]::Clear($plain, 0, $plain.Length)
if ($rsa.ToXmlString($false) -ne [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Server\update-public-key.xml')).Trim()) {
    $rsa.Dispose()
    throw 'The signing key does not match the public key embedded in this client.'
}
$utf8 = New-Object Text.UTF8Encoding($false)

function Sign-File([string]$FilePath) {
    $signature = $rsa.SignData([IO.File]::ReadAllBytes($FilePath), [Security.Cryptography.CryptoConfig]::MapNameToOID('SHA256'))
    [IO.File]::WriteAllText($FilePath + '.sig', [Convert]::ToBase64String($signature), $utf8)
}

try {
    if ($ManualOnly -and ($FullRelease -or $IncludeMusic)) {
        throw 'A manual-install notice cannot include update files or music.'
    }
    if ($ManualOnly -and ($UpdaterVersion -eq 'N/A' -or [string]::IsNullOrWhiteSpace($UpdaterVersion))) {
        throw 'A manual-install notice requires a distinct updater generation.'
    }
    $files = New-Object 'Collections.Generic.List[IO.FileInfo]'
    if ($FullRelease) {
        $excludedFolders = @('Client', 'debug', 'Saved Games', 'Screenshots', 'Replays', 'VersionWriter_CopiedFiles')
        $excludedNames = @('version', 'version.sig', 'version_u', 'version_u.sig', 'VersionConfig.ini', 'VersionWriter.exe', 'RA2MD.ini',
            'RBPolish.ini', 'ReShade.ini', 'ddraw.ini', 'KeyboardMD.ini', 'spawn.ini', 'spawnmap.ini',
            'preupdateexec', 'preupdateexec.sig', 'updateexec', 'updateexec.sig', 'thememd.mix')
        foreach ($file in Get-ChildItem -LiteralPath $modRoot -File -Recurse) {
            $relative = $file.FullName.Substring($modRoot.Length + 1)
            $parts = $relative.Split('\')
            if ($parts[0] -in $excludedFolders -or $parts[0].StartsWith('.') -or
                $file.Extension -in @('.log', '.pdb', '.mapdb', '.dmp') -or $file.Name -like '*.bak*' -or
                ($parts.Length -eq 1 -and $file.Name -in $excludedNames)) { continue }
            $files.Add($file)
        }
    } elseif (-not $ManualOnly) {
    foreach ($dir in @('Resources\Binaries', 'Resources\BinariesNET8', 'Resources\Updater', 'Resources\Translations')) {
        $sourceDir = Join-Path $modRoot $dir
        if (Test-Path -LiteralPath $sourceDir) {
            foreach ($file in Get-ChildItem -LiteralPath $sourceDir -File -Recurse) {
                if ($file.Extension -notin @('.log', '.pdb') -and $file.Name -notlike '*.bak*') { $files.Add($file) }
            }
        }
    }
    foreach ($pattern in @('client*.exe', 'client*.exe.config')) {
        foreach ($file in Get-ChildItem -LiteralPath (Join-Path $modRoot 'Resources') -Filter $pattern -File) { $files.Add($file) }
    }
    foreach ($name in @('ClientDefinitions.ini', 'NetworkDefinitions.ini', 'UpdaterConfig.ini', 'Achievements.ini', 'AchievementsRules.ini', 'AchievementsWindow.ini')) {
        $files.Add((Get-Item -LiteralPath (Join-Path $modRoot ('Resources\' + $name))))
    }
    $files.Add((Get-Item -LiteralPath (Join-Path $modRoot 'Patches\Kaleidoscope.dll')))
    $files.Add((Get-Item -LiteralPath (Join-Path $modRoot 'Patches\Phobos.dll')))
    }
    $versionLine = Get-Content -LiteralPath (Join-Path $modRoot 'version') | Where-Object { $_ -match '^Version=' } | Select-Object -First 1
    if (-not $versionLine) { throw 'The local version file has no game version.' }
    $now = [DateTimeOffset]::UtcNow
    $manifest = New-Object Text.StringBuilder
    if ($UpdaterVersion -match '[\r\n]') { throw 'Invalid updater generation.' }
    [void]$manifest.AppendLine('[DTA]').AppendLine($versionLine).AppendLine('UpdaterVersion=' + $UpdaterVersion).AppendLine()
    $manualUrl = Get-Content -LiteralPath (Join-Path $modRoot 'version') |
        Where-Object { $_ -match '^ManualDownloadURL=' } | Select-Object -First 1
    if ($manualUrl) {
        # VersionWriter's old output can truncate URLs at an embedded equals sign.
        $config = Join-Path $modRoot 'VersionConfig.ini'
        if (Test-Path -LiteralPath $config) {
            $configText = [IO.File]::ReadAllText($config)
            $urlMatch = [regex]::Match($configText, '(?m)^\[ManualDownloadURL\]\s*\r?\n([^;\r\n]+)')
            if ($urlMatch.Success) { $manualUrl = 'ManualDownloadURL=' + $urlMatch.Groups[1].Value.Trim() }
        }
        # Insert this into DTA, ahead of the next section.
        [void]$manifest.AppendLine($manualUrl).AppendLine()
    }
    [void]$manifest.AppendLine('[Security]').AppendLine('HashAlgorithm=SHA256')
    [void]$manifest.AppendLine('Sequence=' + $now.ToUnixTimeSeconds()).AppendLine('ValidUntil=' + $now.AddDays(180).ToUnixTimeSeconds()).AppendLine()
    [void]$manifest.AppendLine('[FileVersions]')
    foreach ($file in $files | Sort-Object FullName -Unique) {
        $relative = $file.FullName.Substring($modRoot.Length + 1).Replace('\', '/')
        $destination = Join-Path $outputRoot $relative
        New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($destination)) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $destination
        $hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()
        [void]$manifest.AppendLine($relative + '=sha256:' + $hash + ',' + [Math]::Ceiling($file.Length / 1024))
    }
    [void]$manifest.AppendLine().AppendLine('[AddOns]')
    if ($IncludeMusic) {
        $music = Get-Item -LiteralPath (Join-Path $modRoot 'thememd.mix')
        Copy-Item -LiteralPath $music.FullName -Destination (Join-Path $outputRoot 'thememd.mix')
        $hash = (Get-FileHash -LiteralPath $music.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        [void]$manifest.AppendLine('Music Pack=sha256:' + $hash + ',' + [Math]::Ceiling($music.Length / 1024))
    }
    [void]$manifest.AppendLine().AppendLine('[ArchivedFiles]')
    $versionPath = Join-Path $outputRoot 'version'
    [IO.File]::WriteAllText($versionPath, $manifest.ToString(), $utf8)
    Sign-File $versionPath
    foreach ($script in @('preupdateexec', 'updateexec')) {
        $scriptPath = Join-Path $outputRoot $script
        $scriptText = New-Object Text.StringBuilder
        [void]$scriptText.AppendLine('[Delete]')
        if ($script -eq 'updateexec') {
            foreach ($relative in $DeleteAfterUpdate | Sort-Object -Unique) {
                $target = [IO.Path]::GetFullPath((Join-Path $modRoot $relative))
                if ([IO.Path]::IsPathRooted($relative) -or $relative.Contains(':') -or
                    -not $target.StartsWith($modRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
                    throw ('Invalid obsolete update file: ' + $relative)
                }
                if (Test-Path -LiteralPath $target) { throw ('Cannot delete a file present in the release: ' + $relative) }
                [void]$scriptText.AppendLine($relative.Replace('\', '/') + '=')
            }
        }
        [void]$scriptText.AppendLine('[Rename]').AppendLine('[RenameFolder]').AppendLine('[DeleteFolder]')
        [IO.File]::WriteAllText($scriptPath, $scriptText.ToString(), $utf8)
        Sign-File $scriptPath
    }
    Write-Output ('Signed publication ready: ' + $outputRoot)
} finally {
    $rsa.Dispose()
}
