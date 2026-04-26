#!/usr/bin/env bash
set -euo pipefail

INSTALL_DIR="/opt/to-jpg-service"
SERVICE_NAME="to-jpg"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PUBLISH_DIR="$SCRIPT_DIR/../Roimarmier.ToJpg.Service"

if [[ $EUID -ne 0 ]]; then
  echo "Run as root: sudo $0"
  exit 1
fi

echo "Building..."
dotnet publish "$PUBLISH_DIR/Roimarmier.ToJpg.Service.csproj" \
  -c Release -r linux-x64 --self-contained true \
  -o "$INSTALL_DIR"

echo "Installing systemd unit..."
cp "$SCRIPT_DIR/to-jpg.service" /etc/systemd/system/"$SERVICE_NAME".service
systemctl daemon-reload
systemctl enable "$SERVICE_NAME"
systemctl restart "$SERVICE_NAME"

echo ""
echo "Service installed and started."
echo "  Status : systemctl status $SERVICE_NAME"
echo "  Logs   : journalctl -fu $SERVICE_NAME"
echo "  Config : $INSTALL_DIR/appsettings.json  (edit WatchPaths, then restart)"
