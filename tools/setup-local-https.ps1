$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$certificateDirectory = Join-Path $repositoryRoot '.local-certs'
$serverCertificatePath = Join-Path $certificateDirectory 'localhost.pfx'
$rootCertificatePath = Join-Path $certificateDirectory 'local-root-ca.cer'
$environmentFile = Join-Path $repositoryRoot '.env'

New-Item -ItemType Directory -Path $certificateDirectory -Force | Out-Null
Write-Host 'Preparing the ignored certificate directory and local password file.'

$environmentContent = if (Test-Path -LiteralPath $environmentFile) {
    [System.IO.File]::ReadAllText($environmentFile)
} else {
    ''
}

$passwordPattern = '(?m)^ASPNETCORE_HTTPS_CERT_PASSWORD=(.*)$'
$passwordMatch = [regex]::Matches($environmentContent, $passwordPattern) |
    Select-Object -Last 1
$certificatePassword = if ($passwordMatch) {
    $passwordMatch.Groups[1].Value.Trim().Trim('"')
} else {
    ''
}

if ([string]::IsNullOrWhiteSpace($certificatePassword)) {
    $certificatePassword = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
    $passwordLine = "ASPNETCORE_HTTPS_CERT_PASSWORD=$certificatePassword"

    if ($passwordMatch) {
        $environmentContent = [regex]::Replace($environmentContent, $passwordPattern, $passwordLine)
        [System.IO.File]::WriteAllText(
            $environmentFile,
            $environmentContent,
            [System.Text.UTF8Encoding]::new($false))
    } elseif (Test-Path -LiteralPath $environmentFile) {
        $separator = if ($environmentContent.Length -gt 0 -and -not $environmentContent.EndsWith("`n")) {
            "`r`n"
        } else {
            ''
        }
        [System.IO.File]::AppendAllText(
            $environmentFile,
            $separator + $passwordLine + "`r`n",
            [System.Text.UTF8Encoding]::new($false))
    } else {
        [System.IO.File]::WriteAllText(
            $environmentFile,
            $passwordLine + "`r`n",
            [System.Text.UTF8Encoding]::new($false))
    }
}

$rootCa = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq 'CN=Esports Training Local Development Root CA' } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $rootCa) {
    Write-Host 'Creating a private development root CA in the current user certificate store.'
    $rootCa = New-SelfSignedCertificate `
        -Type Custom `
        -Subject 'CN=Esports Training Local Development Root CA' `
        -CertStoreLocation Cert:\CurrentUser\My `
        -KeyAlgorithm RSA `
        -KeyLength 3072 `
        -HashAlgorithm SHA256 `
        -KeyUsage CertSign, CRLSign, DigitalSignature `
        -KeyExportPolicy NonExportable `
        -NotAfter (Get-Date).AddYears(5) `
        -TextExtension @('2.5.29.19={text}ca=1&pathlength=0')
}

$rootCertificatePath = Join-Path $certificateDirectory 'local-root-ca.cer'
[System.IO.File]::WriteAllBytes(
    $rootCertificatePath,
    $rootCa.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))

$rootStore = [System.Security.Cryptography.X509Certificates.X509Store]::new(
    'Root',
    [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser)
$rootCertificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
    $rootCertificatePath)
try {
    Write-Host 'Adding the public root CA to the current user trusted root store.'
    $rootStore.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
    $trustedRoot = $rootStore.Certificates |
        Where-Object { $_.Thumbprint -eq $rootCa.Thumbprint } |
        Select-Object -First 1

    if (-not $trustedRoot) {
        $rootStore.Add($rootCertificate)
    }
} finally {
    $rootStore.Close()
    $rootCertificate.Dispose()
}

$sanExtension = '2.5.29.17={text}DNS=localhost&DNS=*.dev.localhost&DNS=*.dev.internal&DNS=host.docker.internal&DNS=host.containers.internal&IPAddress=127.0.0.1&IPAddress=::1'
$serverCertificate = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object {
        $_.Subject -eq 'CN=localhost' -and
        $_.Issuer -eq $rootCa.Subject -and
        $_.HasPrivateKey -and
        $_.NotAfter -gt (Get-Date)
    } |
    Where-Object {
        $san = $_.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.17' }
        $san -and $san.Format($false) -match 'DNS Name=localhost'
    } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $serverCertificate) {
    Write-Host 'Creating a localhost server certificate signed by the development root CA.'
    $serverCertificate = New-SelfSignedCertificate `
        -Type Custom `
        -Subject 'CN=localhost' `
        -Signer $rootCa `
        -CertStoreLocation Cert:\CurrentUser\My `
        -KeyAlgorithm RSA `
        -KeyLength 2048 `
        -HashAlgorithm SHA256 `
        -KeyUsage DigitalSignature, KeyEncipherment `
        -KeyExportPolicy Exportable `
        -NotAfter (Get-Date).AddDays(365) `
        -TextExtension @($sanExtension, '2.5.29.37={text}1.3.6.1.5.5.7.3.1')
}

Export-PfxCertificate `
    -Cert $serverCertificate `
    -FilePath $serverCertificatePath `
    -Password (ConvertTo-SecureString -String $certificatePassword -AsPlainText -Force) `
    -ChainOption BuildChain `
    -Force | Out-Null

$exportedServerCertificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
    $serverCertificatePath,
    $certificatePassword)
try {
    $chain = [System.Security.Cryptography.X509Certificates.X509Chain]::new()
    $chain.ChainPolicy.RevocationMode = [System.Security.Cryptography.X509Certificates.X509RevocationMode]::NoCheck
    if (-not $chain.Build($exportedServerCertificate)) {
        $chainErrors = $chain.ChainStatus |
            ForEach-Object { "$($_.Status): $($_.StatusInformation.Trim())" }
        throw "The local HTTPS certificate chain is invalid: $($chainErrors -join '; ')"
    }
} finally {
    $exportedServerCertificate.Dispose()
}

[System.IO.File]::WriteAllBytes(
    $rootCertificatePath,
    $rootCa.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))

Write-Host 'Local HTTPS PKI is ready and trusted for the current Windows user.'
Write-Host 'Docker receives only localhost.pfx. Share local-root-ca.cer with LAN test clients; never share private keys.'
Write-Host 'Start the local stack with: docker compose --env-file .env -f deploy/compose.yaml up --build --detach'
