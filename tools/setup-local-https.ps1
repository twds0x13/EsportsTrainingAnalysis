$ErrorActionPreference = 'Stop'
$details = [System.Collections.Generic.List[string]]::new()
$rootCa = $null
$serverCertificate = $null
$chainValidated = $false

trap {
    $details.Add("ERROR=$($_.Exception.Message)")
    Write-Output '=== SUMMARY ==='
    Write-Output 'STATUS=FAIL'
    Write-Output 'CERTIFICATE_CHAIN_VALIDATED=False'
    Write-Output 'TRUST_STORE_MODIFIED=False'
    Write-Output '=== DETAILS ==='
    $details | Write-Output
    exit 1
}

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$certificateDirectory = Join-Path $repositoryRoot '.local-certs'
$serverCertificatePath = Join-Path $certificateDirectory 'localhost.pfx'
$serverPublicCertificatePath = Join-Path $certificateDirectory 'localhost.cer'
$rootCertificatePath = Join-Path $certificateDirectory 'local-root-ca.cer'
$environmentFile = Join-Path $repositoryRoot '.env'

New-Item -ItemType Directory -Path $certificateDirectory -Force | Out-Null
$details.Add('Preparing the ignored certificate directory and local password file.')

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

$details.Add('Creating a new private development root CA in the current user personal store.')
$caId = [guid]::NewGuid().ToString('N').Substring(0, 8)
$rootCa = New-SelfSignedCertificate `
    -Type Custom `
    -Subject "CN=Esports Training Local Development Root CA $caId" `
    -CertStoreLocation Cert:\CurrentUser\My `
    -KeyAlgorithm RSA `
    -KeyLength 3072 `
    -HashAlgorithm SHA256 `
    -KeyUsage CertSign, CRLSign, DigitalSignature `
    -KeyExportPolicy NonExportable `
    -NotAfter (Get-Date).AddYears(5) `
    -TextExtension @('2.5.29.19={text}ca=1&pathlength=0')

$rootCertificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
    $rootCa.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
try {
    [System.IO.File]::WriteAllBytes($rootCertificatePath, $rootCertificate.RawData)
} finally {
    $rootCertificate.Dispose()
}

$sanExtension = '2.5.29.17={text}DNS=localhost&DNS=*.dev.localhost&DNS=*.dev.internal&DNS=host.docker.internal&DNS=host.containers.internal&IPAddress=127.0.0.1&IPAddress=::1'
$details.Add('Creating a new localhost server certificate signed by the new root CA.')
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

Export-Certificate -Cert $serverCertificate -FilePath $serverPublicCertificatePath -Force | Out-Null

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
    $chain.ChainPolicy.TrustMode = [System.Security.Cryptography.X509Certificates.X509ChainTrustMode]::CustomRootTrust
    $rootForValidation = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($rootCertificatePath)
    $chain.ChainPolicy.CustomTrustStore.Add($rootForValidation)
    if (-not $chain.Build($exportedServerCertificate)) {
        $chainErrors = $chain.ChainStatus |
            ForEach-Object { "$($_.Status): $($_.StatusInformation.Trim())" }
        throw "The local HTTPS certificate chain is invalid: $($chainErrors -join '; ')"
    }
    if ($chain.ChainElements.Count -ne 2 -or
        $chain.ChainElements[1].Certificate.Thumbprint -ne $rootCa.Thumbprint) {
        throw 'The local HTTPS certificate chain did not terminate at the newly generated root CA.'
    }
    $chainValidated = $true
} finally {
    if ($rootForValidation) {
        $rootForValidation.Dispose()
    }
    $exportedServerCertificate.Dispose()
}

$details.Add("CA_SUBJECT=$($rootCa.Subject)")
$details.Add("CA_THUMBPRINT=$($rootCa.Thumbprint)")
$details.Add("SERVER_SUBJECT=$($serverCertificate.Subject)")
$details.Add("SERVER_ISSUER=$($serverCertificate.Issuer)")
$details.Add("SERVER_THUMBPRINT=$($serverCertificate.Thumbprint)")
$details.Add("CERTIFICATE_CHAIN_VALIDATED=$chainValidated")
$details.Add('TRUST_STORE_MODIFIED=False')
$details.Add('After manually trusting local-root-ca.cer for the current user, Docker receives only localhost.pfx.')
$details.Add('Share only local-root-ca.cer with LAN clients; never share private keys.')
$details.Add('Start the local stack with: docker compose --env-file .env -f deploy/compose.yaml up --build --detach')

Write-Output '=== SUMMARY ==='
Write-Output "STATUS=$(if ($chainValidated) { 'PASS' } else { 'FAIL' })"
Write-Output "CERTIFICATE_CHAIN_VALIDATED=$chainValidated"
Write-Output 'TRUST_STORE_MODIFIED=False'
Write-Output '=== DETAILS ==='
$details | Write-Output
