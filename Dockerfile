# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props ./
COPY src/HeavenArchitecture.Domain/HeavenArchitecture.Domain.csproj src/HeavenArchitecture.Domain/
COPY src/HeavenArchitecture.Application/HeavenArchitecture.Application.csproj src/HeavenArchitecture.Application/
COPY src/HeavenArchitecture.Infrastructure/HeavenArchitecture.Infrastructure.csproj src/HeavenArchitecture.Infrastructure/
COPY src/HeavenArchitecture.Api/HeavenArchitecture.Api.csproj src/HeavenArchitecture.Api/
RUN dotnet restore src/HeavenArchitecture.Api/HeavenArchitecture.Api.csproj

COPY src/ src/
RUN dotnet publish src/HeavenArchitecture.Api/HeavenArchitecture.Api.csproj -c Release -o /app/publish --no-restore

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# QuestPDF (SkiaSharp) needs fontconfig on Linux; curl supports Docker HEALTHCHECK.
RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 curl && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production \
    Storage__LocalPath=/data/storage

RUN mkdir -p /data/storage && chown -R app:app /data
USER app
EXPOSE 8080
VOLUME ["/data"]

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
  CMD sh -c "curl -fsS http://localhost:${PORT:-8080}/health/live || exit 1"

ENTRYPOINT ["sh", "-c", "exec dotnet HeavenArchitecture.Api.dll --urls \"http://+:${PORT:-8080}\""]
