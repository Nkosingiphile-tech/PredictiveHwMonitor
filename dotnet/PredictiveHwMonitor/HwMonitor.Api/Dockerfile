FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY HwMonitor.Contracts/HwMonitor.Contracts.csproj HwMonitor.Contracts/
COPY HwMonitor.Api/HwMonitor.Api.csproj HwMonitor.Api/
RUN dotnet restore HwMonitor.Api/HwMonitor.Api.csproj

COPY HwMonitor.Contracts/ HwMonitor.Contracts/
COPY HwMonitor.Api/ HwMonitor.Api/
RUN dotnet publish HwMonitor.Api/HwMonitor.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "HwMonitor.Api.dll"]