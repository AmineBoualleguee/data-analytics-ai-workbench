# syntax=docker/dockerfile:1

# Multi-stage build. The restore layer is cached by copying only the project and props files
# first, so a source-only change does not re-download packages. The published app is
# framework-dependent (architecture-neutral IL), so the same build runs on the linux/amd64
# and linux/arm64 runtime images — build both with:
#   docker buildx build --platform linux/amd64,linux/arm64 .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore against the csproj + central package management files only.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/DataWorkbench.Domain/*.csproj src/DataWorkbench.Domain/
COPY src/DataWorkbench.Application/*.csproj src/DataWorkbench.Application/
COPY src/DataWorkbench.Infrastructure/*.csproj src/DataWorkbench.Infrastructure/
COPY src/DataWorkbench.Web/*.csproj src/DataWorkbench.Web/
RUN dotnet restore src/DataWorkbench.Web/DataWorkbench.Web.csproj

# Build and publish.
COPY src/ src/
RUN dotnet publish src/DataWorkbench.Web/DataWorkbench.Web.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# curl for the container healthcheck.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app ./

# Run as the non-root user the .NET images provide.
USER $APP_UID

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 \
    CMD curl -fsS http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "DataWorkbench.Web.dll"]
