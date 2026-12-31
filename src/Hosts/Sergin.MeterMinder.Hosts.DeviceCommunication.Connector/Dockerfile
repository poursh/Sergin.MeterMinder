# aspnet, not runtime: the Device Communication module projects carry the Microsoft.AspNetCore.App framework reference.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER app
WORKDIR /app
# The port meters dial into.
EXPOSE 4056
# The port Goldcard DCUs dial into, when Sergin__Connector__Goldcard__Enabled is true.
EXPOSE 4059
# Every interface of the container: a published port does not reach its loopback. Who can reach the port is set where it is
# published.
ENV Sergin__Connector__ListenAddress=0.0.0.0
ENV Sergin__Connector__Goldcard__ListenAddress=0.0.0.0

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
# The whole tree: the project references SharedKernel and Sergin.Dlms and needs Directory.Build.props.
COPY . .
RUN dotnet publish "src/Hosts/Sergin.MeterMinder.Hosts.DeviceCommunication.Connector/Sergin.MeterMinder.Hosts.DeviceCommunication.Connector.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Sergin.MeterMinder.Hosts.DeviceCommunication.Connector.dll"]
