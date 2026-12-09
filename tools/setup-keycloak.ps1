param(
    [string]$ContainerName = 'deploy-keycloak-1',
    [string]$Realm = 'esports',
    [string]$AdminUser = 'admin',
    [string]$AdminPassword = 'admin',
    [string]$DevelopmentUser = 'student',
    [string]$DevelopmentPassword = 'student-local-only-change-me',
    [switch]$LocaleOnly
)

$ErrorActionPreference = 'Stop'

function Invoke-KeycloakAdminInternal {
    param([string[]]$Arguments)
    $output = & docker exec $ContainerName /opt/keycloak/bin/kcadm.sh @Arguments --truststore /tmp/local-root-ca.p12 --trustpass changeit
    if ($LASTEXITCODE -ne 0) {
        throw "Keycloak admin command failed: $($Arguments -join ' ')"
    }
    return $output
}

function Invoke-KeycloakAdmin {
    param([string[]]$Arguments)
    return Invoke-KeycloakAdminInternal $Arguments
}

function Get-KeycloakJson {
    param([string[]]$Arguments)
    $output = Invoke-KeycloakAdmin $Arguments
    $text = ($output -join "`n").Trim()
    if ([string]::IsNullOrWhiteSpace($text)) { return $null }
    return ($text | ConvertFrom-Json)
}

Write-Host "Waiting for Keycloak at https://127.0.0.1:8443 ..."
for ($attempt = 1; $attempt -le 60; $attempt++) {
    try {
        $response = Invoke-WebRequest -Uri 'https://127.0.0.1:8443/realms/master/.well-known/openid-configuration' -UseBasicParsing -SkipCertificateCheck -TimeoutSec 2
        if ($response.StatusCode -eq 200) { break }
    } catch {
        if ($attempt -eq 60) { throw }
    }
    Start-Sleep -Seconds 2
}

docker exec $ContainerName sh -c 'keytool -importcert -noprompt -alias esports-local-root -file /https/local-root-ca.crt -keystore /tmp/local-root-ca.p12 -storetype PKCS12 -storepass changeit >/dev/null 2>&1 || true'
Invoke-KeycloakAdmin @('config', 'credentials', '--server', 'https://127.0.0.1:8443', '--realm', 'master', '--user', $AdminUser, '--password', $AdminPassword) | Out-Null
if ($LocaleOnly) {
    try { Invoke-KeycloakAdmin @('get', "realms/$Realm") | Out-Null } catch { throw "Keycloak realm '$Realm' does not exist." }
    Invoke-KeycloakAdmin @('update', "realms/$Realm", '-s', 'internationalizationEnabled=true', '-s', 'supportedLocales=["zh-CN"]', '-s', 'defaultLocale=zh-CN') | Out-Null
    Write-Host "Keycloak realm '$Realm' now defaults to Simplified Chinese (zh-CN)."
    return
}

$realmExists = $true
try { Invoke-KeycloakAdmin @('get', "realms/$Realm") | Out-Null } catch { $realmExists = $false }
if (-not $realmExists) {
    Invoke-KeycloakAdmin @('create', 'realms', '-s', "realm=$Realm", '-s', 'enabled=true', '-s', 'registrationAllowed=true', '-s', 'loginWithEmailAllowed=true') | Out-Null
}

Invoke-KeycloakAdmin @('update', "realms/$Realm", '-s', 'registrationAllowed=true', '-s', 'internationalizationEnabled=true', '-s', 'supportedLocales=["zh-CN"]', '-s', 'defaultLocale=zh-CN') | Out-Null

$clients = @(Get-KeycloakJson @('get', 'clients', '-r', $Realm, '-q', 'clientId=esports-training-client'))
if ($clients.Count -eq 0) {
    Invoke-KeycloakAdmin @('create', 'clients', '-r', $Realm, '-s', 'clientId=esports-training-client', '-s', 'enabled=true', '-s', 'publicClient=true', '-s', 'standardFlowEnabled=true', '-s', 'directAccessGrantsEnabled=true', '-s', 'protocol=openid-connect', '-s', 'redirectUris=["http://127.0.0.1:49152/callback/*"]', '-s', 'webOrigins=["http://127.0.0.1:49152"]') | Out-Null
    $clients = @(Get-KeycloakJson @('get', 'clients', '-r', $Realm, '-q', 'clientId=esports-training-client'))
}
$clientId = $clients[0].id
Invoke-KeycloakAdmin @('update', "clients/$clientId", '-r', $Realm, '-s', 'publicClient=true', '-s', 'standardFlowEnabled=true', '-s', 'directAccessGrantsEnabled=true', '-s', 'redirectUris=["http://127.0.0.1:49152/callback/*"]', '-s', 'webOrigins=["http://127.0.0.1:49152"]') | Out-Null

$users = @(Get-KeycloakJson @('get', 'users', '-r', $Realm, '-q', "username=$DevelopmentUser"))
if ($users.Count -eq 0) {
    Invoke-KeycloakAdmin @('create', 'users', '-r', $Realm, '-s', "username=$DevelopmentUser", '-s', 'enabled=true', '-s', 'email=student@example.invalid', '-s', 'emailVerified=true', '-s', 'firstName=Student', '-s', 'lastName=Developer') | Out-Null
    $users = @(Get-KeycloakJson @('get', 'users', '-r', $Realm, '-q', "username=$DevelopmentUser"))
}
$userId = $users[0].id
Invoke-KeycloakAdmin @('update', "users/$userId", '-r', $Realm, '-s', 'firstName=Student', '-s', 'lastName=Developer', '-s', 'email=student@example.invalid', '-s', 'emailVerified=true', '-s', 'requiredActions=[]') | Out-Null
Invoke-KeycloakAdmin @('set-password', '-r', $Realm, '--userid', $userId, '--new-password', $DevelopmentPassword, '--temporary=false') | Out-Null

$scopes = @(Get-KeycloakJson @('get', 'client-scopes', '-r', $Realm))
$scope = $scopes | Where-Object { $_.name -eq 'esports-training-api' } | Select-Object -First 1
if ($null -eq $scope) {
    Invoke-KeycloakAdmin @('create', 'client-scopes', '-r', $Realm, '-s', 'name=esports-training-api', '-s', 'protocol=openid-connect', '-s', 'displayName=Esports Training API') | Out-Null
    $scopes = @(Get-KeycloakJson @('get', 'client-scopes', '-r', $Realm))
    $scope = $scopes | Where-Object { $_.name -eq 'esports-training-api' } | Select-Object -First 1
}
$scopeId = $scope.id

$mappers = @(Get-KeycloakJson @('get', "client-scopes/$scopeId/protocol-mappers/models", '-r', $Realm))
if (-not ($mappers | Where-Object { $_.name -eq 'esports-training-api' })) {
    Invoke-KeycloakAdmin @('create', "client-scopes/$scopeId/protocol-mappers/models", '-r', $Realm, '-s', 'name=esports-training-api', '-s', 'protocol=openid-connect', '-s', 'protocolMapper=oidc-audience-mapper', '-s', 'config."included.client.audience"=esports-training-api', '-s', 'config."access.token.claim"=true', '-s', 'config."id.token.claim"=false') | Out-Null
}

$clientMappers = @(Get-KeycloakJson @('get', "clients/$clientId/protocol-mappers/models", '-r', $Realm))
if (-not ($clientMappers | Where-Object { $_.name -eq 'esports-training-api' })) {
    Invoke-KeycloakAdmin @('create', "clients/$clientId/protocol-mappers/models", '-r', $Realm, '-s', 'name=esports-training-api', '-s', 'protocol=openid-connect', '-s', 'protocolMapper=oidc-audience-mapper', '-s', 'config."included.custom.audience"=esports-training-api', '-s', 'config."access.token.claim"=true', '-s', 'config."id.token.claim"=false') | Out-Null
}

$defaultScopes = @(Get-KeycloakJson @('get', "clients/$clientId/default-client-scopes", '-r', $Realm))
if (-not ($defaultScopes | Where-Object { $_.name -eq 'esports-training-api' })) {
    Invoke-KeycloakAdmin @('update', "clients/$clientId/default-client-scopes/$scopeId", '-r', $Realm) | Out-Null
}

Write-Host "Keycloak realm '$Realm' is ready."
Write-Host "Issuer: https://localhost:8443/realms/$Realm"
Write-Host "Client: esports-training-client"
Write-Host "Development user: $DevelopmentUser"
