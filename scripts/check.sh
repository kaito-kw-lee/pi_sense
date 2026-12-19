#!/bin/bash
set -eu
echo "--- Pi Sense / Phase 0 ---"
cat /proc/device-tree/model 2>/dev/null || true
echo
uname -m
cat /etc/os-release
bluetoothctl --version || true
bluetoothctl show || true
systemctl show bluetooth -p ExecStart || true
lsusb || true
ls -l /dev/input/by-id /dev/input/by-path || true
systemctl is-active pi-sense || true
if [ -f /etc/pi-sense/cert.pem ]; then
  openssl x509 -in /etc/pi-sense/cert.pem -noout -fingerprint -sha256
fi
hostname -I
echo "Record phone, Android build, game, mouse DPI and polling rate separately."
