# TeknoHaber klasorunde calistirin. .NET SDK 10 gerekir.
$ErrorActionPreference = "Stop"
dotnet publish src/TeknoHaber.Api -c Release -o yayin
if ($LASTEXITCODE -ne 0) { throw "Derleme basarisiz" }
Compress-Archive -Path yayin\* -DestinationPath yayin.zip -Force
Write-Host "Hazir: yayin.zip"
