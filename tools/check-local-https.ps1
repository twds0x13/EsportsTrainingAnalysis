#Requires -RunAsAdministrator

$ErrorActionPreference = 'Stop'
$details = [System.Collections.Generic.List[string]]::new()
$root = $null
$serverPublic = $null
$serverPfx = $null
$chain = $null
$rootIsCa = $false
$currentUserRootTrusted = $false
$serverFilesMatch = $false
$serverHasPrivateKey = $false
$defaultChainValid = $false
$chainRootMatchesFile = $false

function Write-CheckReport {
    param([int]$Code)

    Write-Output '=== SUMMARY ==='
    Write-Output "STATUS=$(if ($Code -eq 0) { 'PASS' } else { 'FAIL' })"
    Write-Output "PROCESS_IDENTITY=$([System.Security.Principal.WindowsIdentity]::GetCurrent().Name)"
    Write-Output "ROOT_IS_CA=$rootIsCa"
    Write-Output "CURRENTUSER_ROOT_TRUSTED=$currentUserRootTrusted"
    Write-Output "SERVER_FILES_MATCH=$serverFilesMatch"
    Write-Output "SERVER_HAS_PRIVATE_KEY=$serverHasPrivateKey"
    Write-Output "DEFAULT_CHAIN_VALID=$defaultChainValid"
    Write-Output "CHAIN_TERMINAL_MATCHES_ROOT_FILE=$chainRootMatchesFile"
    Write-Output '=== DETAILS ==='
    $details | Write-Output
}

trap {
    $details.Add("ERROR=$($_.Exception.Message)")
    Write-CheckReport -Code 1
    exit 1
}

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$certificateDirectory = Join-Path $repositoryRoot '.local-certs'
$rootCertificatePath = Join-Path $certificateDirectory 'local-root-ca.cer'
$serverCertificatePath = Join-Path $certificateDirectory 'localhost.cer'
$serverPfxPath = Join-Path $certificateDirectory 'localhost.pfx'
$environmentFile = Join-Path $repositoryRoot '.env'
$exitCode = 0

$identity = [System.Security.Principal.WindowsIdentity]::GetCurrent()
$details.Add("PROCESS_IDENTITY=$($identity.Name)")
$details.Add("PROCESS_SID=$($identity.User.Value)")
$details.Add("ENV_USERNAME=$env:USERNAME")
$details.Add("ENV_USERPROFILE=$env:USERPROFILE")
$details.Add('CurrentUser stores below belong to PROCESS_IDENTITY, not necessarily the interactive desktop user.')

foreach ($path in @($rootCertificatePath, $serverCertificatePath, $serverPfxPath, $environmentFile)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required file is missing: $path"
    }
}

$root = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($rootCertificatePath)
$serverPublic = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($serverCertificatePath)
$rootBasicConstraints = $root.Extensions |
    Where-Object { $_.Oid.Value -eq '2.5.29.19' } |
    Select-Object -First 1
$rootIsCa = $false
$rootBasicConstraintsText = 'missing'
if ($rootBasicConstraints -is [System.Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]) {
    $rootIsCa = $rootBasicConstraints.CertificateAuthority
    $rootBasicConstraintsText = $rootBasicConstraints.Format($false)
}
$serverSan = $serverPublic.Extensions |
    Where-Object { $_.Oid.Value -eq '2.5.29.17' } |
    Select-Object -First 1

$passwordPattern = '(?m)^ASPNETCORE_HTTPS_CERT_PASSWORD=(.*)$'
$passwordMatch = [regex]::Matches([System.IO.File]::ReadAllText($environmentFile), $passwordPattern) |
    Select-Object -Last 1
if (-not $passwordMatch) {
    throw 'ASPNETCORE_HTTPS_CERT_PASSWORD was not found in .env.'
}

$password = $passwordMatch.Groups[1].Value.Trim().Trim('"')
$serverPfx = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
    $serverPfxPath,
    $password)

try {
    $details.Add("ROOT_SUBJECT=$($root.Subject)")
    $details.Add("ROOT_THUMBPRINT=$($root.Thumbprint)")
    $details.Add("ROOT_ISSUER=$($root.Issuer)")
    $details.Add("ROOT_VALID_FROM=$($root.NotBefore.ToString('o'))")
    $details.Add("ROOT_VALID_TO=$($root.NotAfter.ToString('o'))")
    $details.Add("ROOT_BASIC_CONSTRAINTS=$rootBasicConstraintsText")
    $details.Add("ROOT_IS_CA=$rootIsCa")

    $serverFilesMatch = $serverPublic.Thumbprint -eq $serverPfx.Thumbprint
    $serverHasPrivateKey = $serverPfx.HasPrivateKey
    $details.Add("SERVER_SUBJECT=$($serverPfx.Subject)")
    $details.Add("SERVER_ISSUER=$($serverPfx.Issuer)")
    $details.Add("SERVER_THUMBPRINT=$($serverPfx.Thumbprint)")
    $details.Add("SERVER_PUBLIC_FILE_MATCH=$serverFilesMatch")
    $details.Add("SERVER_HAS_PRIVATE_KEY=$serverHasPrivateKey")
    $details.Add("SERVER_VALID_FROM=$($serverPfx.NotBefore.ToString('o'))")
    $details.Add("SERVER_VALID_TO=$($serverPfx.NotAfter.ToString('o'))")
    $details.Add("SERVER_SAN=$(if ($serverSan) { $serverSan.Format($false) } else { 'missing' })")

    if ($serverPfx.Issuer -ne $root.Subject) {
        $details.Add('ERROR=The server certificate issuer does not match the root certificate subject.')
        $exitCode = 1
    }
    if ($serverPublic.Thumbprint -ne $serverPfx.Thumbprint) {
        $details.Add('ERROR=localhost.cer does not match the public certificate in localhost.pfx.')
        $exitCode = 1
    }
    if (-not $serverPfx.HasPrivateKey) {
        $details.Add('ERROR=localhost.pfx does not contain a private key.')
        $exitCode = 1
    }
    if (-not $rootIsCa) {
        $details.Add('ERROR=The root certificate is missing CA basic constraints.')
        $exitCode = 1
    }

    foreach ($location in @(
        [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser,
        [System.Security.Cryptography.X509Certificates.StoreLocation]::LocalMachine
    )) {
        foreach ($storeName in @('Root', 'CA', 'My')) {
            $store = [System.Security.Cryptography.X509Certificates.X509Store]::new($storeName, $location)
            try {
                $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadOnly)
                $rootMatches = @($store.Certificates | Where-Object { $_.Thumbprint -eq $root.Thumbprint })
                $serverMatches = @($store.Certificates | Where-Object { $_.Thumbprint -eq $serverPfx.Thumbprint })
                $details.Add("STORE=$location\$storeName ROOT_MATCHES=$($rootMatches.Count) SERVER_MATCHES=$($serverMatches.Count)")
                if ($location -eq [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser -and
                    $storeName -eq 'Root') {
                    $currentUserRootTrusted = $rootMatches.Count -gt 0
                }
            } finally {
                $store.Close()
            }
        }
    }

    $chain = [System.Security.Cryptography.X509Certificates.X509Chain]::new()
    $chain.ChainPolicy.RevocationMode = [System.Security.Cryptography.X509Certificates.X509RevocationMode]::NoCheck
    $chainValid = $chain.Build($serverPfx)
    $defaultChainValid = $chainValid
    $details.Add("DEFAULT_CHAIN_VALID=$chainValid")
    $details.Add("CHAIN_STATUS=$((@($chain.ChainStatus | ForEach-Object { "$($_.Status): $($_.StatusInformation.Trim())" }) -join '; '))")
    $details.Add("CHAIN_ELEMENTS=$((@($chain.ChainElements | ForEach-Object { "$($_.Certificate.Subject) [$($_.Certificate.Thumbprint)]" }) -join ' -> '))")
    $chainRootMatchesFile = $chain.ChainElements.Count -gt 0 -and
        $chain.ChainElements[$chain.ChainElements.Count - 1].Certificate.Thumbprint -eq $root.Thumbprint
    $details.Add("CHAIN_TERMINAL_MATCHES_ROOT_FILE=$chainRootMatchesFile")
    if (-not $chainValid) {
        $exitCode = 1
    }
    if (-not $chainRootMatchesFile) {
        $details.Add('ERROR=The default chain does not terminate at local-root-ca.cer.')
        $exitCode = 1
    }
    if (-not $currentUserRootTrusted) {
        $details.Add('ERROR=The root CA is not present in this process identity CurrentUser\Root store.')
        $exitCode = 1
    }
} finally {
    if ($chain) {
        $chain.Dispose()
    }
    $serverPfx.Dispose()
    $serverPublic.Dispose()
    $root.Dispose()
}

Write-CheckReport -Code $exitCode
exit $exitCode
