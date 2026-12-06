FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
# The state file's folder, owned by the app user: a named volume mounted here takes its ownership, so it is writable.
RUN mkdir -p /var/simulator && chown app:app /var/simulator
USER app
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
# The whole tree: the build relies on Directory.Build.props and Directory.Packages.props at the root.
COPY . .
RUN dotnet publish "tools/Sergin.MeterMinder.DeviceSimulator/Sergin.MeterMinder.DeviceSimulator.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Sergin.MeterMinder.DeviceSimulator.dll"]
