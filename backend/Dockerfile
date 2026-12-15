# One target per executable: api, worker and migrate.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Project files first: the packages are downloaded again only when these change.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/OrderFlow.Core/OrderFlow.Core.csproj src/OrderFlow.Core/
COPY src/OrderFlow.Api/OrderFlow.Api.csproj src/OrderFlow.Api/
COPY src/OrderFlow.Worker/OrderFlow.Worker.csproj src/OrderFlow.Worker/
COPY src/OrderFlow.Migrator/OrderFlow.Migrator.csproj src/OrderFlow.Migrator/
RUN dotnet restore src/OrderFlow.Api \
    && dotnet restore src/OrderFlow.Worker \
    && dotnet restore src/OrderFlow.Migrator

COPY src/ src/
RUN dotnet publish src/OrderFlow.Api --no-restore -p:UseAppHost=false -o /publish/api \
    && dotnet publish src/OrderFlow.Worker --no-restore -p:UseAppHost=false -o /publish/worker \
    && dotnet publish src/OrderFlow.Migrator --no-restore -p:UseAppHost=false -o /publish/migrate

# The base images define APP_UID, a user without privileges, and make ASP.NET Core listen on port 8080.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /publish/api ./
USER $APP_UID
ENTRYPOINT ["dotnet", "OrderFlow.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS worker
WORKDIR /app
COPY --from=build /publish/worker ./
USER $APP_UID
ENTRYPOINT ["dotnet", "OrderFlow.Worker.dll"]

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS migrate
WORKDIR /app
COPY --from=build /publish/migrate ./
USER $APP_UID
ENTRYPOINT ["dotnet", "OrderFlow.Migrator.dll"]
