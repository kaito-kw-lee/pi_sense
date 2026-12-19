#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ "$(id -u)" != 0 || "$(uname -m)" != aarch64 ]]; then
    echo 'Run sudo bash scripts/install.sh on a dedicated Raspberry Pi OS Lite 64-bit host.'
    exit 1
fi
export DEBIAN_FRONTEND=noninteractive
if [[ "${1:-}" != --update ]]; then
apt-get update
apt-get install -y --no-upgrade --no-install-recommends bluez python3 python3-dbus python3-gi gir1.2-glib-2.0 python3-evdev python3-pyudev openssl rustc cargo gcc libc6-dev usbutils rfkill
fi
cargo test --offline --locked --manifest-path core/Cargo.toml
cargo build --offline --locked --release --manifest-path core/Cargo.toml
python3 -B -m unittest discover -s tests
getent group bluetooth >/dev/null || groupadd --system bluetooth
id pisense >/dev/null 2>&1 || useradd --system --user-group --home-dir /var/lib/pi-sense --shell /usr/sbin/nologin pisense
install -d -m 755 /opt/pi-sense
install -d -m 750 -o root -g pisense /etc/pi-sense
install -d -m 700 -o pisense -g pisense /var/lib/pi-sense
systemctl stop pi-sense.service 2>/dev/null || true
install -m 644 pi/*.py pi/default.json scripts/bluetooth.py core/target/release/libpi_sense.so /opt/pi-sense/
install -m 644 pi/pi-sense.service /etc/systemd/system/pi-sense.service
install -m 644 pi/pi-sense-mode.socket pi/pi-sense-mode@.service /etc/systemd/system/
install -m 755 scripts/pi-sense /usr/local/sbin/pi-sense
systemctl daemon-reload
systemctl enable --now pi-sense-mode.socket
if [[ ! -s /etc/pi-sense/key.pem || ! -s /etc/pi-sense/cert.pem ]]; then
    umask 077
    openssl req -x509 -newkey rsa:3072 -nodes -days 1825 -subj "/CN=Pi Sense" \
        -keyout /etc/pi-sense/key.pem -out /etc/pi-sense/cert.pem
    umask 022
fi
chown root:pisense /etc/pi-sense/{key,cert}.pem
chmod 640 /etc/pi-sense/{key,cert}.pem
mode=generic
if [[ -s /etc/pi-sense/mode ]]; then mode=$(cat /etc/pi-sense/mode); fi
systemctl enable bluetooth pi-sense
if [[ "${1:-}" == --update && -f /etc/pi-sense/mode && -f /etc/systemd/system/bluetooth.service.d/80-pi-sense.conf ]]; then
    systemctl start pi-sense
    echo 'Updated Pi Sense. Check sudo pi-sense status.'
    exit 0
fi
/usr/local/sbin/pi-sense mode "$mode"
/usr/local/sbin/pi-sense enroll
echo 'Next: sudo pi-sense pair'
