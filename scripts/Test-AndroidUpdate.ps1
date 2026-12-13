#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$PreviousApk,
    [Parameter(Mandatory)][string]$CandidateApk,
    [Parameter(Mandatory)][string]$BuildTools,
    [string]$Certificate = (Join-Path $env:LOCALAPPDATA 'GosTekSigning/release.cer')
)

$ErrorActionPreference = 'Stop'

function Read-GosTekPackage([string]$Path) {
    $file = (Resolve-Path -LiteralPath $Path).Path
    $signers = & (Join-Path $BuildTools 'apksigner.bat') verify --print-certs $file
    if ($LASTEXITCODE) { throw "Недействительная подпись APK $file" }
    $digests = @($signers | Where-Object { $_ -match '^Signer #\d+ certificate SHA-256 digest:' })
    if ($digests.Count -ne 1 -or $digests[0] -notmatch 'digest: ([0-9a-f]{64})$') {
        throw "Не удалось определить единственный сертификат APK $file"
    }
    $digest = $Matches[1]
    $info = & (Join-Path $BuildTools 'aapt.exe') dump badging $file
    if ($LASTEXITCODE -or $info[0] -notmatch "^package: name='([^']+)' versionCode='(\d+)'") {
        throw "Не удалось прочитать идентификатор и код версии APK $file"
    }
    [pscustomobject]@{ Package = $Matches[1]; VersionCode = [long]$Matches[2]; SHA256 = $digest }
}

$previous = Read-GosTekPackage $PreviousApk
$candidate = Read-GosTekPackage $CandidateApk
$previous, $candidate | Format-List
$trusted = (Get-FileHash -LiteralPath $Certificate -Algorithm SHA256).Hash
if ($candidate.Package -ne 'com.companyname.gostek' -or $previous.Package -ne $candidate.Package) {
    throw 'Пакеты не соответствуют идентификатору GosTek.'
}
if ($candidate.SHA256 -ne $trusted) { throw 'APK подписан не утверждённым ключом выпуска.' }
if ($candidate.SHA256 -ne $previous.SHA256) {
    throw 'Сертификаты различаются. Остановите обновление и сохраните установленное приложение с данными.'
}
if ($candidate.VersionCode -le $previous.VersionCode) { throw 'Для выпуска увеличьте код версии.' }
Write-Output 'Базовые проверки пройдены. Проверьте обновление и сохранность данных на тестовом устройстве.'
