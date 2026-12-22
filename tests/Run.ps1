# Use a unique QA database and a private app process. Never use the project's database.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dbName = 'RoomIQ_Test_' + [guid]::NewGuid().ToString('N')
$instance = '(localdb)\MSSQLLocalDB'
$created = $false
$testApp = $null
$log = Join-Path ([IO.Path]::GetTempPath()) "$dbName.log"
$errors = "$log.errors"
$https = $env:ROOMIQ_TEST_HTTPS -eq '1'
$publicCert = "$log.pem"

Push-Location -LiteralPath $root
try {
    dotnet build RoomIQ.csproj --configuration Release --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    sqlcmd -S $instance -E -C -b -d master -Q "CREATE DATABASE [$dbName]"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot create the temporary test database' }
    $created = $true

    $env:ConnectionStrings__DefaultConnection = "Server=$instance;Database=$dbName;Trusted_Connection=True;TrustServerCertificate=True;"
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:Admin__Password = "Qa!$([guid]::NewGuid())"
    $env:ASPNETCORE_URLS = if ($https) { 'https://127.0.0.1:0' } else { 'http://127.0.0.1:0' }
    $testApp = Start-Process -FilePath dotnet -ArgumentList '.\bin\Release\net9.0\RoomIQ.dll' -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError $errors
    $address = $null
    for ($i = 0; $i -lt 180; $i++) {
        if ($testApp.HasExited) { break }
        $match = Select-String -LiteralPath $log -Pattern 'Now listening on: (https?://127\.0\.0\.1:\d+)' | Select-Object -First 1
        if ($match) {
            $address = $match.Matches[0].Groups[1].Value
            break
        }
        Start-Sleep -Milliseconds 300
    }
    if (!$address) {
        Get-Content -LiteralPath $errors, $log -Tail 12
        throw 'Test server did not start'
    }
    if ($https) {
        # Validate the local endpoint with Windows before sharing its public cert with Node.
        $address = $address.Replace('127.0.0.1', 'localhost')
        $client = [Net.Sockets.TcpClient]::new('127.0.0.1', ([uri]$address).Port)
        $tls = [Net.Security.SslStream]::new($client.GetStream())
        try {
            $tls.AuthenticateAsClient('localhost')
            [IO.File]::WriteAllText($publicCert, $tls.RemoteCertificate.ExportCertificatePem())
            $env:NODE_EXTRA_CA_CERTS = $publicCert
            Write-Output "Verified $($tls.SslProtocol) on $address"
        } finally {
            $tls.Dispose()
            $client.Dispose()
        }
    }
    node .\tests\flows.cjs $address
    if ($LASTEXITCODE -ne 0) {
        Get-Content -LiteralPath $errors, $log -Tail 120 |
            Select-String -Pattern 'fail:|Exception|Error Number:|deadlock|conflicted' |
            Select-Object -First 16
        throw 'Browser test failed'
    }
}
finally {
    if ($testApp -and !$testApp.HasExited) {
        Stop-Process -Id $testApp.Id -Force
        $testApp.WaitForExit()
    }
    Pop-Location
    if ($created -and $dbName -cmatch '^RoomIQ_Test_[a-f0-9]{32}$') {
        sqlcmd -S $instance -E -C -b -d master -Q "DROP DATABASE [$dbName]"
        if ($LASTEXITCODE -ne 0) { throw "Check temporary database $dbName" }
    }
    Remove-Item -LiteralPath $log, $errors, $publicCert -ErrorAction SilentlyContinue
}
