$ErrorActionPreference = 'Stop'
$backendPath = Split-Path -Parent $PSScriptRoot
$environmentPath = Join-Path $backendPath '.env'
if (!(Test-Path -LiteralPath $environmentPath)) {
    $secretBytes = [byte[]]::new(32)
    [Security.Cryptography.RandomNumberGenerator]::Fill($secretBytes)
    $password = [Convert]::ToHexString($secretBytes).ToLowerInvariant()
    "MONGO_USERNAME=cars24dev`nMONGO_PASSWORD=$password" | Set-Content -LiteralPath $environmentPath -Encoding utf8
}
$settings = @{}
Get-Content -LiteralPath $environmentPath | ForEach-Object {
    if ($_ -match '^(MONGO_USERNAME|MONGO_PASSWORD)=(.+)$') { $settings[$matches[1]] = $matches[2] }
}
if (!$settings.MONGO_USERNAME -or !$settings.MONGO_PASSWORD) { throw 'The .env file must contain MONGO_USERNAME and MONGO_PASSWORD.' }
$username = [Uri]::EscapeDataString($settings.MONGO_USERNAME)
$password = [Uri]::EscapeDataString($settings.MONGO_PASSWORD)
$localPath = Join-Path $backendPath 'appsettings.Local.json'
function ConvertTo-Hashtable {
    param([Parameter(Mandatory = $false)] $InputObject)

    if ($null -eq $InputObject) { return $null }
    if ($InputObject -is [System.Collections.IDictionary]) {
        $result = @{}
        foreach ($key in $InputObject.Keys) {
            $result[$key] = ConvertTo-Hashtable $InputObject[$key]
        }
        return $result
    }
    if ($InputObject -is [PSCustomObject]) {
        $result = @{}
        foreach ($property in $InputObject.PSObject.Properties) {
            $result[$property.Name] = ConvertTo-Hashtable $property.Value
        }
        return $result
    }
    if ($InputObject -is [System.Collections.IEnumerable] -and $InputObject -isnot [string]) {
        return @($InputObject | ForEach-Object { ConvertTo-Hashtable $_ })
    }
    return $InputObject
}

$localSettings = if (Test-Path -LiteralPath $localPath) {
    ConvertTo-Hashtable (Get-Content -Raw -LiteralPath $localPath | ConvertFrom-Json)
} else { @{} }
if (!$localSettings.MongoSettings) { $localSettings.MongoSettings = @{} }
$localSettings.MongoSettings.ConnectionString = "mongodb://${username}:${password}@localhost:27018/?authSource=admin&replicaSet=rs0&directConnection=true"
$localSettings.MongoSettings.DatabaseName = 'cars24_dev'
$localSettings | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $localPath -Encoding utf8
$frontendEnvironment = Join-Path (Split-Path -Parent $backendPath) 'frontend/.env.local'
if (!(Test-Path -LiteralPath $frontendEnvironment)) {
    'NEXT_PUBLIC_API_URL=http://localhost:5035' | Set-Content -LiteralPath $frontendEnvironment -Encoding utf8
}
Push-Location $backendPath
try {
    docker compose up -d mongodb
    if ($LASTEXITCODE -ne 0) { throw 'MongoDB could not be started. Check Docker Desktop and port 27018.' }
} finally { Pop-Location }
Write-Host 'Development configuration ready. Database: localhost:27018. API: dotnet run --launch-profile http. Frontend: npm run dev.'
