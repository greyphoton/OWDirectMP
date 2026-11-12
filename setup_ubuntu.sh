#!/bin/bash
set -e

echo "============================================================"
echo "   OWDirectMP Server - Automated Setup for Ubuntu"
echo "============================================================"

# Install .NET 8 SDK if not present
if ! command -v dotnet &> /dev/null; then
    echo "[1/4] Installing .NET 8 SDK..."
    sudo apt update
    sudo apt install -y dotnet-sdk-8.0
else
    echo "[1/4] .NET SDK is already installed: $(dotnet --version)"
fi

# Build Server
echo "[2/4] Building OWDirectMP.Server..."
dotnet build OWDirectMP.Server/OWDirectMP.Server.csproj -c Release

# Allow port 7777 in UFW
echo "[3/4] Configuring firewall..."
sudo ufw allow 7777/tcp || true

# Setup systemd service
SERVICE_PATH="/etc/systemd/system/owdirectmp.service"
WORK_DIR=$(pwd)
CURRENT_USER=$(whoami)

echo "[4/4] Creating systemd service ($SERVICE_PATH)..."
sudo tee "$SERVICE_PATH" > /dev/null <<EOF
[Unit]
Description=OWDirectMP Standalone Server (Outer Wilds)
After=network-online.target
Wants=network-online.target

[Service]
Type=simple
User=$CURRENT_USER
WorkingDirectory=$WORK_DIR
ExecStart=/usr/bin/dotnet $WORK_DIR/OWDirectMP.Server/bin/Release/net8.0/OWDirectMP.Server.dll --port 7777
Restart=always
RestartSec=5
KillSignal=SIGTERM

[Install]
WantedBy=multi-user.target
EOF

sudo systemctl daemon-reload
sudo systemctl enable --now owdirectmp

echo "============================================================"
echo "   OWDirectMP Server is now running as a service!"
echo "   Check status : sudo systemctl status owdirectmp"
echo "   View live logs: sudo journalctl -u owdirectmp -f"
echo "============================================================"
