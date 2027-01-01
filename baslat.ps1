# Uygulamayı yerelde başlatır.  Kullanım (depo kökünde):  .\baslat.ps1
# Anahtarlar depo kökündeki appsettings.Sunum.json / appsettings.Yerel.json dosyalarından okunur (depoda yoktur, commit edilmez).
foreach ($dosya in 'appsettings.Sunum.json', 'appsettings.Yerel.json') {
    $yol = Join-Path $PSScriptRoot $dosya
    if (-not (Test-Path $yol)) { continue }
    $a = Get-Content $yol -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($a.Groq.ApiKey)   { $env:Groq__ApiKey = $a.Groq.ApiKey }
    if ($a.Gemini.ApiKey) { $env:Gemini__ApiKey = $a.Gemini.ApiKey }
    if ($a.Telegram.Token) { $env:Telegram__Token = $a.Telegram.Token }
}
dotnet run --project (Join-Path $PSScriptRoot 'src\TeknoHaber.Api')
