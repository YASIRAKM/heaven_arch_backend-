<#
.SYNOPSIS
  DESTRUCTIVE. Drops every table in the target database and reloads the WorkLedger schema, seed and (optionally) demo data.

.DESCRIPTION
  Reads the connection string from the Api project's user-secrets (ConnectionStrings:DefaultConnection) unless
  -ConnectionString is given, so no password is stored in this file. You must type the database name in
  -ConfirmDatabase to proceed.

.EXAMPLE
  # Aiven defaultdb from user-secrets, with demo data
  .\docs\database\reset-database.ps1 -ConfirmDatabase defaultdb -IncludeDemo
#>
param(
    [Parameter(Mandatory)] [string] $ConfirmDatabase,
    [string] $ConnectionString,
    [switch] $IncludeDemo,
    [string] $MySql = "C:\Program Files\MySQL\MySQL Server 8.0\bin\mysql.exe"
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\..\.."
$sql = Join-Path $PSScriptRoot 'sql'

if (-not $ConnectionString) {
    $line = dotnet user-secrets list --project "$root\src\HeavenArchitecture.Api" | Where-Object { $_ -like 'ConnectionStrings:DefaultConnection = *' }
    if (-not $line) { throw 'ConnectionStrings:DefaultConnection is not set in user-secrets.' }
    $ConnectionString = ($line -split ' = ', 2)[1]
}
$cs = @{}
foreach ($part in $ConnectionString.Split(';')) {
    if ($part -match '^\s*([^=]+?)\s*=\s*(.*)$') { $cs[$Matches[1].ToLowerInvariant()] = $Matches[2] }
}
$server = $cs['server']; $port = if ($cs['port']) { $cs['port'] } else { '3306' }
$db = $cs['database']; $user = if ($cs['user']) { $cs['user'] } else { $cs['user id'] }
$ssl = if ($cs['sslmode'] -and $cs['sslmode'] -ne 'None' -and $cs['sslmode'] -ne 'Disabled') { 'REQUIRED' } else { 'DISABLED' }

if ($ConfirmDatabase -ne $db) { throw "Refusing: -ConfirmDatabase '$ConfirmDatabase' does not match the connection's database '$db' on $server." }

# Password goes through MYSQL_PWD for the child process only (never on the command line or in a file).
$env:MYSQL_PWD = $cs['password']
try {
    $common = @("--host=$server", "--port=$port", "--user=$user", "--ssl-mode=$ssl", "--default-character-set=utf8mb4", "--database=$db")
    $files = @('99_reset_database.sql', '02_schema.sql', '03_seed.sql')
    if ($IncludeDemo) { $files += '04_demo_data.sql' }
    foreach ($f in $files) {
        Write-Host "==> $f on $server/$db"
        Get-Content -Raw -Encoding UTF8 (Join-Path $sql $f) | & $MySql @common
        if ($LASTEXITCODE -ne 0) { throw "$f failed (exit $LASTEXITCODE)." }
    }
    & $MySql @common --table -e "SELECT COUNT(*) AS Tables FROM information_schema.tables WHERE table_schema = DATABASE(); SELECT Email FROM Users;"
}
finally { Remove-Item Env:MYSQL_PWD -ErrorAction SilentlyContinue }
