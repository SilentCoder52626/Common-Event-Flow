# syntax=docker/dockerfile:1
# CommonEventFlow API. Two images from one build:
#   docker build --target api      -t eventflow-api .       the web API (runtime only, non-root)
#   docker build --target migrator -t eventflow-migrator .  applies EF Core migrations, then exits
# Settings come from environment variables only (ConnectionStrings__Default, Jwt__SigningKey, ...):
# no appsettings.json is copied in (see .dockerignore).

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
# Restore first, from the project files alone, so the layer is reused until a package changes.
COPY global.json Directory.Build.props EventFlow.sln ./
COPY .config/dotnet-tools.json .config/
COPY src/EventFlow.Domain/EventFlow.Domain.csproj src/EventFlow.Domain/
COPY src/EventFlow.Application/EventFlow.Application.csproj src/EventFlow.Application/
COPY src/EventFlow.Infrastructure/EventFlow.Infrastructure.csproj src/EventFlow.Infrastructure/
COPY src/EventFlow.Api/EventFlow.Api.csproj src/EventFlow.Api/
RUN dotnet restore src/EventFlow.Api/EventFlow.Api.csproj && dotnet tool restore
COPY src/ src/
# Code analysis runs in CI on every push (its rules live in the repository's .editorconfig, outside
# this build context); the image build compiles the same code without repeating it.
RUN dotnet publish src/EventFlow.Api/EventFlow.Api.csproj -c Release --no-restore -o /out/api \
        -p:UseAppHost=false -p:RunAnalyzers=false
# A self-contained migrations executable: needs only a connection string at run time. Building it
# reuses the publish step's compiled output and runs the app's startup to find the model, which wants connection strings; these are never used.
RUN ConnectionStrings__Default="Server=unused;Database=unused" ConnectionStrings__Redis="unused:6379" \
    dotnet ef migrations bundle --configuration Release --no-build \
        -p src/EventFlow.Infrastructure -s src/EventFlow.Api -o /out/migrator/efbundle --force

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS migrator
WORKDIR /app
COPY --from=build /out/migrator/ ./
# The bundle starts the app's host to find the database model, and the host insists on a Redis
# connection string; migrations never use it, so this placeholder is never contacted.
ENV ConnectionStrings__Redis=unused:6379
USER $APP_UID
# The connection string is passed explicitly so nothing else is needed (no app settings).
ENTRYPOINT ["/bin/sh", "-c", "exec ./efbundle --connection \"$ConnectionStrings__Default\""]

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS api
WORKDIR /app
# Uploaded event images live in a volume mounted here; created now so the non-root user owns it.
RUN mkdir -p /app/storage && chown "$APP_UID" /app/storage
COPY --from=build /out/api/ ./
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Storage__LocalRoot=/app/storage \
    DOTNET_gcServer=0
USER $APP_UID
EXPOSE 8080
# No curl in the base image: bash's /dev/tcp asks /health/live (the process is up) instead.
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=3 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health/live HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && grep -q ' 200 ' <&3"]
ENTRYPOINT ["dotnet", "EventFlow.Api.dll"]
