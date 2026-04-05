# Phase 14 — Packaging & Distribution

**Goal**: Produce self-contained, cross-platform binaries and a multi-arch Docker image.
Automate everything with GitHub Actions CI/CD so every push to `main` releases artefacts
to GitHub Releases, GHCR, and NuGet.

**Estimated effort**: 3 days  
**Prerequisite**: All phases 0–13 complete; build must be error-free on all target RIDs.

---

## Publish Targets

### Self-Contained Binaries

One binary per platform; no .NET runtime required on the target machine.

| Target | RID | Binary Name | Notes |
|---|---|---|---|
| Windows x64 | `win-x64` | `beep-stream.exe` | Single-file, self-contained |
| Linux x64 | `linux-x64` | `beep-stream` | Single-file, self-contained |
| Linux ARM64 | `linux-arm64` | `beep-stream` | Raspberry Pi 4, ARM servers |
| macOS x64 | `osx-x64` | `beep-stream` | Intel Mac |
| macOS ARM64 | `osx-arm64` | `beep-stream` | Apple Silicon |

Publish command (release build):
```bash
dotnet publish Beep.StreamingEvents.Console/Beep.StreamingEvents.Console.csproj \
  -c Release \
  -r linux-x64 \
  --self-contained true \
  /p:PublishSingleFile=true \
  /p:DebugType=none \
  /p:DebugSymbols=false \
  -o ./dist/linux-x64
```

### Trimming (optional feature flag)

```xml
<!-- Controlled via a property, not default — requires testing -->
<PublishTrimmed Condition="'$(EnableTrimming)' == 'true'">true</PublishTrimmed>
<TrimmerRootDescriptor>trimmer-roots.xml</TrimmerRootDescriptor>
```

A `trimmer-roots.xml` preserves Spectre assemblies and dynamic providers.

---

## Docker Multi-Architecture Image

### `Dockerfile` (updated from Phase 0)

```dockerfile
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY . .
RUN dotnet restore "Beep.StreamingEvents.Console/Beep.StreamingEvents.Console.csproj"
WORKDIR /src/Beep.StreamingEvents.Console
RUN dotnet build -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
VOLUME /data
ENV BEEP_NODE_ID=node-01
ENV BEEP_STORAGE_PROVIDER=sqlite
ENV BEEP_STORAGE_SQLITE_CONNSTR="Data Source=/data/node.db"
COPY --from=publish /app/publish .
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD dotnet beep-stream.dll health --format json || exit 1
ENTRYPOINT ["dotnet", "beep-stream.dll"]
CMD ["daemon"]
```

### Multi-Arch Build (GHCR)

```bash
docker buildx create --use --name beep-builder
docker buildx build \
  --platform linux/amd64,linux/arm64 \
  --tag ghcr.io/the-tech-idea/beep-stream:latest \
  --tag ghcr.io/the-tech-idea/beep-stream:$VERSION \
  --push \
  -f Beep.StreamingEvents.Console/Dockerfile \
  .
```

---

## `PublishProfiles/` — MSBuild Publish Profiles

Create one `.pubxml` per platform in `Beep.StreamingEvents.Console/Properties/PublishProfiles/`:

### `linux-x64.pubxml`
```xml
<?xml version="1.0" encoding="utf-8"?>
<Project>
  <PropertyGroup>
    <Configuration>Release</Configuration>
    <Platform>Any CPU</Platform>
    <RuntimeIdentifier>linux-x64</RuntimeIdentifier>
    <SelfContained>true</SelfContained>
    <PublishSingleFile>true</PublishSingleFile>
    <PublishDir>./dist/linux-x64/</PublishDir>
    <DebugType>none</DebugType>
    <DebugSymbols>false</DebugSymbols>
  </PropertyGroup>
</Project>
```

Repeat for `win-x64.pubxml`, `linux-arm64.pubxml`, `osx-x64.pubxml`, `osx-arm64.pubxml`.

---

## GitHub Actions CI/CD

### `.github/workflows/ci.yml` — Build & Test (every push/PR)

```yaml
name: CI

on:
  push:
    branches: [main, develop, 'feature/**']
  pull_request:
    branches: [main]

jobs:
  build-test:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - name: Setup .NET 10
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '10.0.x'
      - name: Restore
        run: dotnet restore Beep.StreamingEvents.sln
      - name: Build
        run: dotnet build Beep.StreamingEvents.sln -c Release --no-restore
      - name: Test
        run: dotnet test Beep.StreamingEvents.sln --no-build -c Release --logger trx
      - name: Upload test results
        uses: actions/upload-artifact@v4
        if: always()
        with:
          name: test-results
          path: '**/*.trx'
```

### `.github/workflows/release.yml` — Release (on Git tag `v*.*.*`)

```yaml
name: Release

on:
  push:
    tags: ['v*.*.*']

permissions:
  contents: write
  packages: write

jobs:
  publish-binaries:
    strategy:
      matrix:
        os: [ubuntu-latest, windows-latest, macos-latest]
        rid: [linux-x64, linux-arm64, win-x64, osx-x64, osx-arm64]
        exclude:
          - os: windows-latest
            rid: linux-x64
          - os: windows-latest
            rid: linux-arm64
          - os: windows-latest
            rid: osx-x64
          - os: windows-latest
            rid: osx-arm64
          - os: ubuntu-latest
            rid: win-x64
          - os: ubuntu-latest
            rid: osx-x64
          - os: ubuntu-latest
            rid: osx-arm64
          - os: macos-latest
            rid: linux-x64
          - os: macos-latest
            rid: linux-arm64
          - os: macos-latest
            rid: win-x64
    runs-on: ${{ matrix.os }}
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '10.0.x'
      - name: Publish ${{ matrix.rid }}
        run: |
          dotnet publish Beep.StreamingEvents.Console/Beep.StreamingEvents.Console.csproj \
            -c Release -r ${{ matrix.rid }} \
            --self-contained true \
            /p:PublishSingleFile=true \
            /p:DebugType=none \
            -o ./dist/${{ matrix.rid }}
      - name: Compress
        shell: bash
        run: |
          VERSION=${GITHUB_REF_NAME#v}
          cd dist/${{ matrix.rid }}
          if [[ "${{ matrix.rid }}" == win-* ]]; then
            zip -r ../../beep-stream-${VERSION}-${{ matrix.rid }}.zip .
          else
            tar czf ../../beep-stream-${VERSION}-${{ matrix.rid }}.tar.gz .
          fi
      - name: Upload to Release
        uses: softprops/action-gh-release@v2
        with:
          files: "beep-stream-*"

  publish-docker:
    runs-on: ubuntu-latest
    needs: publish-binaries
    steps:
      - uses: actions/checkout@v4
      - name: Log in to GHCR
        uses: docker/login-action@v3
        with:
          registry: ghcr.io
          username: ${{ github.actor }}
          password: ${{ secrets.GITHUB_TOKEN }}
      - name: Set up Docker Buildx
        uses: docker/setup-buildx-action@v3
      - name: Build and push multi-arch
        uses: docker/build-push-action@v5
        with:
          context: .
          file: Beep.StreamingEvents.Console/Dockerfile
          platforms: linux/amd64,linux/arm64
          push: true
          tags: |
            ghcr.io/the-tech-idea/beep-stream:latest
            ghcr.io/the-tech-idea/beep-stream:${{ github.ref_name }}
```

---

## Version Injection

Version sourced from the Git tag via MSBuild property in `Directory.Build.props`:

```xml
<PropertyGroup>
  <Version Condition="'$(VERSION)' != ''">$(VERSION)</Version>
  <Version Condition="'$(VERSION)' == ''">0.0.0-local</Version>
</PropertyGroup>
```

GitHub Actions sets `VERSION=${GITHUB_REF_NAME#v}` before `dotnet publish`.

Displayed in banner and `beep-stream --version`:
```
beep-stream 1.0.0 (build 2026-03-24)
```

---

## Installation Scripts

### `install.sh` (Linux / macOS)

```bash
#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:-latest}"
OS="$(uname -s | tr '[:upper:]' '[:lower:]')"
ARCH="$(uname -m)"

case "$ARCH" in
  x86_64)  ARCH="x64" ;;
  aarch64) ARCH="arm64" ;;
  arm64)   ARCH="arm64" ;;
  *)       echo "Unsupported arch: $ARCH"; exit 1 ;;
esac

RID="${OS}-${ARCH}"
URL="https://github.com/The-Tech-Idea/Beep.StreamingEvents/releases/latest/download/beep-stream-${VERSION}-${RID}.tar.gz"

echo "Installing beep-stream ${VERSION} for ${RID}..."
curl -fsSL "$URL" | tar -xz -C /usr/local/bin/
chmod +x /usr/local/bin/beep-stream
echo "✓ beep-stream installed: $(beep-stream --version)"
```

### `install.ps1` (Windows, PowerShell)

```powershell
param([string]$Version = "latest")

$RID = "win-x64"
$Url = "https://github.com/The-Tech-Idea/Beep.StreamingEvents/releases/latest/download/beep-stream-${Version}-${RID}.zip"
$Dest = "$env:ProgramFiles\BeepStream"

Write-Host "Installing beep-stream to $Dest..."
New-Item -ItemType Directory -Force $Dest | Out-Null
Invoke-WebRequest -Uri $Url -OutFile "$env:TEMP\beep-stream.zip"
Expand-Archive "$env:TEMP\beep-stream.zip" -DestinationPath $Dest -Force
Write-Host "✓ beep-stream installed."
Write-Host "  Add '$Dest' to your PATH to use from anywhere."
```

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Properties/PublishProfiles/linux-x64.pubxml` | Publish profile |
| `Properties/PublishProfiles/linux-arm64.pubxml` | Publish profile |
| `Properties/PublishProfiles/win-x64.pubxml` | Publish profile |
| `Properties/PublishProfiles/osx-x64.pubxml` | Publish profile |
| `Properties/PublishProfiles/osx-arm64.pubxml` | Publish profile |
| `.github/workflows/ci.yml` | Build + test workflow |
| `.github/workflows/release.yml` | Tag → binaries + Docker |
| `scripts/install.sh` | Linux/macOS installer |
| `scripts/install.ps1` | Windows installer |
| `Directory.Build.props` | Version injection |

---

## Deliverables Checklist

- [ ] 5 × `.pubxml` publish profiles
- [ ] `Directory.Build.props` with version injection
- [ ] `.github/workflows/ci.yml`
- [ ] `.github/workflows/release.yml`
- [ ] `scripts/install.sh`
- [ ] `scripts/install.ps1`
- [ ] Docker multi-arch build verified locally with `docker buildx`
- [ ] `beep-stream --version` prints correct version from tag
- [ ] Release workflow tested with a `v0.0.1` tag on a branch

---

## Acceptance Criteria

1. `dotnet publish -r linux-x64 --self-contained` produces a single `beep-stream` binary under 100 MB.
2. The binary runs on a clean Linux machine with no .NET runtime installed.
3. `docker buildx build --platform linux/amd64,linux/arm64 --push` succeeds.
4. `docker pull ghcr.io/the-tech-idea/beep-stream:latest` works after release.
5. Pushing a `v1.0.0` tag triggers `release.yml` and attaches 5 archives to the GitHub Release.
6. `./scripts/install.sh` installs the binary to `/usr/local/bin/beep-stream` on Ubuntu.
7. `beep-stream --version` prints `1.0.0` after installation from a `v1.0.0` release.
