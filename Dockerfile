# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY nuget.config .

COPY TSQR.Autheo.slnx .
COPY src/TSQR.Autheo.Domain/ ./src/TSQR.Autheo.Domain/
COPY src/TSQR.Autheo.Application/ ./src/TSQR.Autheo.Application/
COPY src/TSQR.Autheo.Infrastructure/ ./src/TSQR.Autheo.Infrastructure/
COPY src/TSQR.Autheo.WebApi/ ./src/TSQR.Autheo.WebApi/

RUN --mount=type=secret,id=nuget_token \
    GITHUB_PACKAGES_TOKEN="$(cat /run/secrets/nuget_token)" \
    dotnet restore ./src/TSQR.Autheo.WebApi/TSQR.Autheo.WebApi.csproj
RUN dotnet publish ./src/TSQR.Autheo.WebApi/TSQR.Autheo.WebApi.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update && apt-get install -y curl --no-install-recommends && rm -rf /var/lib/apt/lists/*
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
ENV ASPNETCORE_ENVIRONMENT=Production

COPY --from=build /app/publish .

USER $APP_UID
ENTRYPOINT ["dotnet", "TSQR.Autheo.WebApi.dll"]
