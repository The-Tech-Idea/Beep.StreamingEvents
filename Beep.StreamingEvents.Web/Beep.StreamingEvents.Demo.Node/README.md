# Demo.Node

Runnable Beep.StreamingEvents node demos live here. The examples are split by scenario so you can run a quick single-node path, packaging patterns such as saga/outbox/connectors, or platform demos such as geo-replication and stream functions without editing `Program.cs`.

## Prerequisites

- .NET 10 SDK for local runs
- This repo checked out next to `BeepDM` when building the Docker image, because the core streaming project references sibling BeepDM projects
- From the repo root, use `Beep.StreamingEvents.Web/Beep.StreamingEvents.Demo.Node/Beep.StreamingEvents.Demo.Node.csproj`

## Local Runs

From the repo root:

```powershell
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- quickstart
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- cluster
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- schema-registry
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- dlq-retry
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- saga
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- outbox
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- connectors
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- geo
dotnet run --project .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Demo.Node\Beep.StreamingEvents.Demo.Node.csproj -- functions
```

## Config Files

`config/single-node.json`
Single-node quick start.

`config/beep-node-leader.json`
`config/beep-node-follower-1.json`
`config/beep-node-follower-2.json`
Three-node cluster profiles backed by the shared file-storage directory.

`config/schema-registry.json`
Schema registration and compatibility demo profile.

`config/dlq-retry.json`
Poison-message and replay demo profile.

`config/saga-pattern.json`
Saga orchestration and compensation demo profile.

`config/outbox-pattern.json`
Transactional outbox demo profile.

`config/connectors.json`
Connector demo template. The demo creates an isolated temp copy at runtime so repeated runs do not reuse old inbox/export state.

`config/geo-replication.json`
Geo-replication demo template. The demo creates isolated temp cluster storage roots at runtime.

`config/functions.json`
Functions demo template. The demo creates an isolated temp storage root at runtime.

## Example Notes

`quickstart`
Creates one topic, publishes three messages, and consumes them back on a single file-backed node.

`cluster`
Runs the long-lived three-node cluster watcher using the leader/follower config profiles.

`schema-registry`
Registers schemas, validates payloads, and demonstrates compatible versus incompatible changes.

`dlq-retry`
Sends a poison message through retries, DLQ persistence, remediation, and replay.

`saga`
Runs successful and compensating order flows through the existing saga runtime.

`outbox`
Commits a business row and outbox row in SQLite, then starts the dispatcher and validates drain to the topic.

`connectors`
Deploys the built-in file-system source and sink connectors from an isolated temp workspace.

`geo`
Starts two storage-backed clusters and validates replication from `cluster-a` into `cluster-b`.

`functions`
Deploys three custom functions through `FunctionManager` because the built-in expression fields are metadata only today; the demo validates filter, transform, and aggregate outputs.

## Docker

The Docker image uses `Beep.StreamingEvents.Web/Beep.StreamingEvents.Demo.Node/Dockerfile` with the build context rooted at the parent folder that contains both `Beep.StreamingEvents` and `BeepDM`.

From `Beep.StreamingEvents.Web/Beep.StreamingEvents.Demo.Node`:

```powershell
docker compose -f docker/docker-compose.single.yml up --build
docker compose -f docker/docker-compose.cluster.yml up --build
docker compose -f docker/docker-compose.full.yml up --build
```

`docker-compose.single.yml`
Runs the single-node quickstart and persists `./beep-single-node-data` through a named volume.

`docker-compose.cluster.yml`
Runs three long-lived demo nodes using the leader and follower config files with a shared named volume mounted at `/app/beep-shared-data`.

`docker-compose.full.yml`
Starts the cluster trio plus the one-shot scenario demos. The scenario containers exit after success; the cluster services continue running until stopped.
