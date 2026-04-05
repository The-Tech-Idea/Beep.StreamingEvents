# Phase 0 — Project Foundation

**Goal**: Replace the stub `Program.cs` with a compilable multi-mode entry point, wire DI,
and confirm cross-platform build + Docker image generation.

**Estimated effort**: 3 days  
**Prerequisite**: None — this is the starting phase.

---

## 0.1 — csproj Overhaul

Replace `Beep.StreamingEvents.Console.csproj` with:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>beep-stream</AssemblyName>
    <RootNamespace>TheTechIdea.Beep.StreamandEvents.Console</RootNamespace>
    <DockerDefaultTargetOS>Linux</DockerDefaultTargetOS>
    <RuntimeIdentifiers>win-x64;linux-x64;linux-arm64;osx-x64;osx-arm64</RuntimeIdentifiers>
  </PropertyGroup>

  <ItemGroup>
    <!-- Streaming platform core + all storage providers -->
    <ProjectReference Include="..\Beep.StreamingEvents\Beep.StreamingEvents.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.Sqlite\Beep.StreamingEvents.Sqlite.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.LiteDB\Beep.StreamingEvents.LiteDB.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.SqlServer\Beep.StreamingEvents.SqlServer.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.PostgreSql\Beep.StreamingEvents.PostgreSql.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.Redis\Beep.StreamingEvents.Redis.csproj" />
    <!-- Console framework -->
    <PackageReference Include="Spectre.Console"     Version="0.*" />
    <PackageReference Include="Spectre.Console.Cli" Version="0.*" />
    <PackageReference Include="Microsoft.Extensions.Hosting"                          Version="10.*" />
    <PackageReference Include="Microsoft.Extensions.Configuration.Json"               Version="10.*" />
    <PackageReference Include="Microsoft.Extensions.Configuration.EnvironmentVariables" Version="10.*" />
    <PackageReference Include="Microsoft.Extensions.Configuration.CommandLine"        Version="10.*" />
  </ItemGroup>
</Project>
```

---

## 0.2 — Entry-Point Dispatch (`Program.cs`)

Three entry modes driven by the first argument:

| Invocation | Mode |
|---|---|
| `beep-stream` (no args) | Interactive REPL |
| `beep-stream daemon` | Long-running `IHost` daemon |
| `beep-stream <any-command>` | One-shot headless command via `Spectre.Console.Cli` |

```csharp
// Program.cs — sketch
var mode = args.Length == 0 ? "repl"
         : args[0].Equals("daemon", StringComparison.OrdinalIgnoreCase) ? "daemon"
         : "command";

return mode switch
{
    "repl"    => await BeepRepl.RunAsync(args),
    "daemon"  => await DaemonHost.RunAsync(args),
    _         => await CommandDispatch.RunAsync(args)
};
```

---

## 0.3 — `PlatformHost.cs` — DI Root

Responsibilities:
- Search for `beep-node.json` in: current directory → `~/.beep/` → `/etc/beep/`
- Read `BEEP_*` environment variables (override any config key)
- Select storage backend via `BEEP_STORAGE_PROVIDER` (default: `inmemory`)
- Build a `BeepStreamConfigFile` from the resolved configuration
- Register the correct provider factory via `BeepStreaming.RegisterProviderFactory`
- Register singleton `IBeepStreamNode` (or `IBeepStreamCluster` for cluster mode)
- Expose a static `IServiceProvider Services` for command classes to resolve from

```csharp
// PlatformHost.cs — key method sketch
public static IHost Build(string[] args)
{
    return Host.CreateDefaultBuilder(args)
        .ConfigureAppConfiguration((ctx, cfg) =>
        {
            cfg.AddJsonFile("beep-node.json", optional: true)
               .AddJsonFile(Path.Combine(Environment.GetFolderPath(
                   Environment.SpecialFolder.UserProfile), ".beep", "beep-node.json"), optional: true)
               .AddEnvironmentVariables("BEEP_")
               .AddCommandLine(args);
        })
        .ConfigureServices((ctx, services) =>
        {
            var provider = ctx.Configuration["storageProvider"] ?? "inmemory";
            services.AddSingleton(sp => BuildStreamNode(provider, ctx.Configuration));
            services.AddHostedService<NodeDaemonService>();
        })
        .Build();
}
```

---

## 0.4 — Config File Schema (`beep-node.json`)

Default template saved to `appsettings/beep-node.default.json`:

```json
{
  "nodeId": "node-01",
  "role": "ControllerBroker",
  "storageProvider": "sqlite",
  "storage": {
    "sqlite":     { "connectionString": "Data Source=./beep-data/node.db" },
    "litedb":     { "connectionString": "Filename=./beep-data/node.litedb" },
    "postgres":   { "connectionString": "Host=localhost;Database=beep;Username=beep;Password=secret" },
    "sqlserver":  { "connectionString": "Server=localhost;Database=beep;Integrated Security=true" },
    "redis":      { "connectionString": "localhost:6379" }
  },
  "cluster": {
    "enabled": false,
    "seeds": [],
    "replicationFactor": 1
  },
  "topics": [],
  "http": {
    "enabled": false,
    "port": 9090
  }
}
```

Environment variable mapping (all under `BEEP_` prefix):

| Env var | Config key |
|---|---|
| `BEEP_NODE_ID` | `nodeId` |
| `BEEP_ROLE` | `role` |
| `BEEP_STORAGE_PROVIDER` | `storageProvider` |
| `BEEP_STORAGE_SQLITE_CONNSTR` | `storage:sqlite:connectionString` |
| `BEEP_STORAGE_POSTGRES_CONNSTR` | `storage:postgres:connectionString` |
| `BEEP_STORAGE_SQLSERVER_CONNSTR` | `storage:sqlserver:connectionString` |
| `BEEP_STORAGE_REDIS_CONNSTR` | `storage:redis:connectionString` |
| `BEEP_CLUSTER_ENABLED` | `cluster:enabled` |
| `BEEP_CLUSTER_SEEDS` | `cluster:seeds` |

---

## 0.5 — Dockerfile Updates

```dockerfile
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY . .
RUN dotnet restore "Beep.StreamingEvents.Console/Beep.StreamingEvents.Console.csproj"
WORKDIR "/src/Beep.StreamingEvents.Console"
RUN dotnet build -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app

# Storage data volume
VOLUME /data

# Documented env vars
ENV BEEP_NODE_ID=node-01
ENV BEEP_STORAGE_PROVIDER=sqlite
ENV BEEP_STORAGE_SQLITE_CONNSTR="Data Source=/data/node.db"

COPY --from=publish /app/publish .

# Health check uses the built-in health command
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD dotnet beep-stream.dll health --format json || exit 1

ENTRYPOINT ["dotnet", "beep-stream.dll"]
CMD ["daemon"]
```

---

## 0.6 — `docker-compose.yml` (single-node SQLite starter)

```yaml
version: "3.9"

services:
  beep-node:
    build:
      context: ..
      dockerfile: Beep.StreamingEvents.Console/Dockerfile
    environment:
      BEEP_NODE_ID: node-01
      BEEP_STORAGE_PROVIDER: sqlite
      BEEP_STORAGE_SQLITE_CONNSTR: "Data Source=/data/node.db"
    volumes:
      - beep-data:/data
    restart: unless-stopped

volumes:
  beep-data:
```

---

## Deliverables Checklist

- [ ] `Beep.StreamingEvents.Console.csproj` — rewritten with all project references + packages
- [ ] `Program.cs` — 3-mode entry dispatcher (~60 lines)
- [ ] `PlatformHost.cs` — DI builder, config hierarchy, provider selection (~120 lines)
- [ ] `appsettings/beep-node.default.json` — template config with all providers
- [ ] `appsettings/beep-node.production.json` — production template (postgres, cluster-ready)
- [ ] `Dockerfile` — updated with `VOLUME /data`, `HEALTHCHECK`, `ENV` stubs
- [ ] `docker-compose.yml` — single-node SQLite starter
- [ ] Build passes: `dotnet build Beep.StreamingEvents.sln` — zero errors

---

## Acceptance Criteria

1. `dotnet run` (no args) prints the REPL welcome banner and accepts input.
2. `dotnet run -- daemon` starts a node and prints `Node node-01 started` then blocks.
3. `dotnet run -- node status` exits 0 and prints a table.
4. `docker build` succeeds and `docker run` starts the daemon.
5. A `BEEP_NODE_ID=my-node` env var overrides the config file value — verified via `node status`.
