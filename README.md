# ToJpg Service

A lightweight background service that automatically converts HEIC/HEIF photos to JPG. Runs silently at idle priority — it won't compete with other processes for CPU or I/O.

## How it works

On startup the service scans every configured directory for existing `.heic`/`.heif` files, then keeps watching those directories in real time using OS-native file system events (inotify on Linux, ReadDirectoryChangesW on Windows). No polling — zero CPU usage between conversions.

When a file is detected:
1. Wait a short settle delay to let the writer finish
2. Convert to JPG at the configured quality and resolution
3. Verify the output is a valid, readable image
4. Delete the original only if verification passes

If the output file is unreadable for any reason (disk full, write error, etc.), the original `.heic` is kept and the corrupt `.jpg` is removed.

## Requirements

- [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- No other external dependencies — HEIC decoding is bundled via [Magick.NET](https://github.com/dlemstra/Magick.NET)

> **Linux note:** Magick.NET bundles its own native ImageMagick libraries with HEIC support included. No system-level `libheif` installation is required.

## Configuration

Edit `appsettings.json` in the installation directory:

```json
{
  "ToJpg": {
    "WatchPaths": [
      "/home/user/Photos",
      "D:\\Users\\User\\Pictures"
    ],
    "JpgQuality": 90,
    "MaxWidth": 1920,
    "MaxHeight": 1080,
    "DeleteOriginal": true,
    "MaxConcurrentConversions": 2,
    "SettleDelayMs": 1500
  }
}
```

| Setting | Default | Description |
|---|---|---|
| `WatchPaths` | `[]` | Directories to scan and watch (recursive). Supports environment variables. |
| `JpgQuality` | `90` | JPEG compression quality (1–100). |
| `MaxWidth` | `1920` | Maximum output width in pixels. |
| `MaxHeight` | `1080` | Maximum output height in pixels. |
| `DeleteOriginal` | `true` | Delete the `.heic` after a verified successful conversion. |
| `MaxConcurrentConversions` | `2` | Number of files converted in parallel. Reduce to lower memory usage. |
| `SettleDelayMs` | `1500` | Milliseconds to wait after a file is detected before reading it. |

### Resize behaviour

Images are resized to fit within the `MaxWidth × MaxHeight` bounding box. The aspect ratio is always preserved and images smaller than the bounding box are never upscaled.

| Original | Output (1920×1080 box) |
|---|---|
| 4032×3024 (landscape) | 1440×1080 |
| 3024×4032 (portrait) | 810×1080 |
| 4032×2268 (16:9) | 1920×1080 |
| 800×600 (small) | 800×600 _(unchanged)_ |

## Installation

### Linux (systemd)

```bash
sudo bash install/install-linux.sh
```

The script publishes a self-contained binary, copies it to `/opt/to-jpg-service`, installs the systemd unit, and starts the service. The unit runs at `Nice=19` with `IOSchedulingClass=idle` — fully transparent to everything else on the system.

```bash
# Check status
systemctl status to-jpg

# Follow logs
journalctl -fu to-jpg

# Restart after editing appsettings.json
systemctl restart to-jpg
```

### Windows (Windows Service)

Run in an elevated PowerShell:

```powershell
.\install\Install-WindowsService.ps1
```

The service is registered as `ToJpg` with delayed auto-start and runs at normal priority (Windows does not expose an idle-class equivalent for services; keep `MaxConcurrentConversions` low if the machine is loaded).

```powershell
# Check status
Get-Service ToJpg

# View logs — Event Viewer > Application, Source: ToJpg
eventvwr

# Restart after editing appsettings.json
Restart-Service ToJpg
```

## Running locally (development)

```bash
# Uses appsettings.Development.json — watches /tmp/heic-test by default
DOTNET_ENVIRONMENT=Development dotnet run --project Roimarmier.ToJpg.Service/
```

## Building manually

```bash
# Linux self-contained binary
dotnet publish Roimarmier.ToJpg.Service/ -c Release -r linux-x64 --self-contained true -o ./out

# Windows self-contained binary
dotnet publish Roimarmier.ToJpg.Service/ -c Release -r win-x64 --self-contained true -o ./out
```
