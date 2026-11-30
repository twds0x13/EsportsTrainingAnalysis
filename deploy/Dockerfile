FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /workspace

COPY src/server/EsportsTraining.sln src/server/
COPY src/server/Api/EsportsTraining.Api.csproj src/server/Api/
COPY src/server/Application/EsportsTraining.Application.csproj src/server/Application/
COPY src/server/Application/packages.lock.json src/server/Application/
COPY src/server/Domain/EsportsTraining.Domain.csproj src/server/Domain/
COPY src/server/Domain/packages.lock.json src/server/Domain/
COPY src/server/Infrastructure/EsportsTraining.Infrastructure.csproj src/server/Infrastructure/
COPY src/server/Infrastructure/packages.lock.json src/server/Infrastructure/
COPY src/server/Api/packages.lock.json src/server/Api/
COPY tests/Server.UnitTests/EsportsTraining.Server.UnitTests.csproj tests/Server.UnitTests/
COPY tests/Server.UnitTests/packages.lock.json tests/Server.UnitTests/
COPY tests/Integration.Tests/EsportsTraining.Integration.Tests.csproj tests/Integration.Tests/
COPY tests/Integration.Tests/packages.lock.json tests/Integration.Tests/
RUN dotnet restore src/server/EsportsTraining.sln --locked-mode

COPY src/server/ src/server/
RUN dotnet publish src/server/Api/EsportsTraining.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=https://+:8443
EXPOSE 8443
COPY --from=build /app/publish .
COPY deploy/start-api.sh /usr/local/bin/start-api.sh
RUN chmod +x /usr/local/bin/start-api.sh
ENTRYPOINT ["/usr/local/bin/start-api.sh"]
