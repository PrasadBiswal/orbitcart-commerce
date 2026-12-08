# syntax=docker/dockerfile:1
# One Dockerfile for all 12 services. Build with:  docker build --build-arg SERVICE=identity-api -t orbitcart/identity-api .
ARG DOTNET_VERSION=10.0

# ---------- build stage: has the .NET SDK, never shipped ----------
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
ARG SERVICE
WORKDIR /src

# 1) Build settings + project files only, then restore (cached until a package changes)
COPY global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/building-blocks/Orbitcart.BuildingBlocks.csproj src/building-blocks/
COPY src/services/${SERVICE}/${SERVICE}.csproj src/services/${SERVICE}/
RUN dotnet restore src/services/${SERVICE}/${SERVICE}.csproj

# 2) Source code, then a Release publish
COPY src/building-blocks/ src/building-blocks/
COPY src/services/${SERVICE}/ src/services/${SERVICE}/
RUN dotnet publish src/services/${SERVICE}/${SERVICE}.csproj -c Release --no-restore -o /app \
 && mv /app/${SERVICE} /app/service

# ---------- runtime stage: small, no shell, no SDK, non-root ----------
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION}-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["./service"]
