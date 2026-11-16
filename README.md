# DevZhuk API

ASP.NET Core 11 API with Swagger UI. Requires .NET SDK 11.0.100 or a newer stable .NET 11 SDK (see `global.json`).

```powershell
dotnet build DevZhuk.API/DevZhuk.API.csproj
dotnet run --project DevZhuk.API/DevZhuk.API.csproj --launch-profile http
```

Swagger: http://localhost:5078/swagger

Example endpoint: http://localhost:5078/WeatherForecast

On this workstation, the SDK is installed alongside the repositories. Before running dotnet in a new PowerShell session:

```powershell
$env:DOTNET_ROOT = 'D:\Projects\devzhuk\.dotnet'
$env:PATH = "$env:DOTNET_ROOT;" + $env:PATH
```

Docker build and runtime images target .NET 11. Azure pipeline YAML files were intentionally left unchanged.
