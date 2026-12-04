# SavePoint: one container serving the API and the built frontend.
# Build from the repository root:  docker build -t savepoint .
#
# Runs as non-root, works with a read-only root filesystem (writable: /tmp and /data),
# listens on ASPNETCORE_URLS (default http://+:8080 inside the container; publish it as
# 127.0.0.1:<port> so only the reverse proxy on the host can reach it). Plain HTTP: the proxy does TLS.

# ---- 1. Frontend ---------------------------------------------------------------------------
FROM node:22-alpine AS frontend
WORKDIR /src
COPY SavePointFrontend/package.json SavePointFrontend/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY SavePointFrontend/ ./
# Same-origin API: no VITE_API_BASE_URL needed when the backend serves the frontend.
RUN npm run build

# ---- 2. Backend ----------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
# Restore first (cached layer), then copy the rest.
COPY SavePointBackend/SavePoint.Common/SavePoint.Common.csproj SavePoint.Common/
COPY SavePointBackend/SavePoint.Entities/SavePoint.Entities.csproj SavePoint.Entities/
COPY SavePointBackend/SavePoint.DAL/SavePoint.DAL.csproj SavePoint.DAL/
COPY SavePointBackend/SavePoint.BusinessLogic/SavePoint.BusinessLogic.csproj SavePoint.BusinessLogic/
COPY SavePointBackend/SavePoint.Host/SavePoint.Host.csproj SavePoint.Host/
RUN dotnet restore SavePoint.Host/SavePoint.Host.csproj
COPY SavePointBackend/ ./
RUN dotnet publish SavePoint.Host/SavePoint.Host.csproj -c Release -o /app --no-restore \
      /p:UseAppHost=false /p:DisableFrontendBuild=true

# ---- 3. Runtime ----------------------------------------------------------------------------
# Chiseled: no shell, no package manager, non-root by default.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=backend /app ./
COPY --from=frontend /src/dist ./wwwroot

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:8080 \
    App__DataPath=/data \
    # Workstation GC and conservative memory use: the app shares a small server.
    DOTNET_gcServer=0 \
    DOTNET_GCConserveMemory=5 \
    # No diagnostics IPC socket (keeps the read-only filesystem happy).
    DOTNET_EnableDiagnostics=0

VOLUME ["/data"]

# Exec form works without a shell: the app has a built-in "healthcheck" mode that calls /healthz.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD ["dotnet", "SavePoint.Host.dll", "healthcheck"]

ENTRYPOINT ["dotnet", "SavePoint.Host.dll"]
