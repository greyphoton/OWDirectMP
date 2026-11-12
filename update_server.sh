#!/bin/bash
set -e

echo "=== Pulling latest changes from Git ==="
git pull origin main

echo "=== Rebuilding OWDirectMP.Server ==="
dotnet build OWDirectMP.Server/OWDirectMP.Server.csproj -c Release

echo "=== Restarting owdirectmp service ==="
if sudo systemctl is-active --quiet owdirectmp; then
    sudo systemctl restart owdirectmp
    echo "✓ owdirectmp service restarted successfully!"
else
    echo "Service is not active. Starting it now..."
    sudo systemctl start owdirectmp
fi

echo "=== Status ==="
sudo systemctl status owdirectmp --no-pager
