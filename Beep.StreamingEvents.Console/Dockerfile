# See https://aka.ms/customizecontainer to learn how to customize your debug container.

# ── base ──────────────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
USER $APP_UID
WORKDIR /app

# ── build ─────────────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY . .
RUN dotnet restore "Beep.StreamingEvents.Console/Beep.StreamingEvents.Console.csproj"
WORKDIR "/src/Beep.StreamingEvents.Console"
RUN dotnet build "Beep.StreamingEvents.Console.csproj" -c $BUILD_CONFIGURATION -o /app/build

# ── publish ───────────────────────────────────────────────────────────────────
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "Beep.StreamingEvents.Console.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# ── final ─────────────────────────────────────────────────────────────────────
FROM base AS final
WORKDIR /app

# Persistent storage volume
VOLUME /data

# Environment variable defaults (override at runtime with -e or docker-compose)
ENV BEEP_NODE__ID=node-01
ENV BEEP_STORAGE__PROVIDER=sqlite
# Double-underscore = nested config key separator (.NET Configuration convention)
ENV BEEP_STORAGE__SQLITE__CONNECTION__STRING="Data Source=/data/node.db"

COPY --from=publish /app/publish .

# Health check — uses the built-in health command (Phase 10)
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
  CMD dotnet beep-stream.dll health --format json || exit 1

ENTRYPOINT ["dotnet", "beep-stream.dll"]
CMD ["daemon"]
