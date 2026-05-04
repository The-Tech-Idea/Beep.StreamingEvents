# ── base ──────────────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
USER $APP_UID
WORKDIR /app

# ── build ─────────────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Copy solution-level props first (sets version numbers)
COPY ["Beep.StreamingEvents/Directory.Build.props", "Beep.StreamingEvents/"]

# Restore only the projects we need
COPY ["Beep.StreamingEvents/Beep.StreamingEvents.Web/Beep.StreamingEvents.Demo.Node/Beep.StreamingEvents.Demo.Node.csproj", "Beep.StreamingEvents/Beep.StreamingEvents.Web/Beep.StreamingEvents.Demo.Node/"]
COPY ["Beep.StreamingEvents/Beep.StreamingEvents/Beep.StreamingEvents.csproj", "Beep.StreamingEvents/Beep.StreamingEvents/"]
COPY ["Beep.StreamingEvents/Beep.StreamingEvents.Sqlite/Beep.StreamingEvents.Sqlite.csproj", "Beep.StreamingEvents/Beep.StreamingEvents.Sqlite/"]

# Copy BeepDM dependency (models/engine referenced by Beep.StreamingEvents)
COPY ["BeepDM/DataManagementModelsStandard/DataManagementModels.csproj", "BeepDM/DataManagementModelsStandard/"]
COPY ["BeepDM/DataManagementEngineStandard/DataManagementEngine.csproj", "BeepDM/DataManagementEngineStandard/"]

RUN dotnet restore "Beep.StreamingEvents/Beep.StreamingEvents.Web/Beep.StreamingEvents.Demo.Node/Beep.StreamingEvents.Demo.Node.csproj"

# Copy remaining source
COPY Beep.StreamingEvents/ ./Beep.StreamingEvents/
COPY BeepDM/ ./BeepDM/

WORKDIR "/src/Beep.StreamingEvents/Beep.StreamingEvents.Web/Beep.StreamingEvents.Demo.Node"
RUN dotnet build "Beep.StreamingEvents.Demo.Node.csproj" -c $BUILD_CONFIGURATION -o /app/build

# ── publish ───────────────────────────────────────────────────────────────────
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "Beep.StreamingEvents.Demo.Node.csproj" \
    -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# ── final ─────────────────────────────────────────────────────────────────────
FROM base AS final
WORKDIR /app

# Default env vars — override at runtime or in docker-compose / Aspire
ENV BEEP_nodeId=demo-node
ENV BEEP_role=Broker
ENV BEEP_metricsPort=9090

EXPOSE 9090

# Health check using the /health endpoint
HEALTHCHECK --interval=15s --timeout=5s --start-period=10s --retries=3 \
  CMD wget -qO- http://localhost:9090/health || exit 1

COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "beep-demo-node.dll"]
