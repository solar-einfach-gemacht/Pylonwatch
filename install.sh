#!/usr/bin/env bash
# =============================================================================
# PylonWatch: Installation und Update für Raspberry Pi und andere Linux-Rechner
#
# Aufruf (ein Befehl, im Terminal des Raspberry Pi):
#   curl -fsSL https://github.com/solar-einfach-gemacht/PylonWatch/releases/latest/download/install.sh | bash
#
# Derselbe Befehl aktualisiert eine vorhandene Installation. Deine Einstellungen (settings.json)
# und alle aufgezeichneten Daten (Ordner data) bleiben dabei erhalten.
#
# Einstellbar über Umgebungsvariablen (normalerweise nicht nötig):
#   PW_REPO       GitHub-Repository (Standard: solar-einfach-gemacht/PylonWatch)
#   PW_VERSION    "latest" oder eine bestimmte Version, z. B. v1.0.0
#   PW_DIR        Installationsordner (Standard: ~/pylontech)
#   PW_NO_SERVICE 1 = keinen Autostart einrichten
# =============================================================================
set -euo pipefail

REPO="${PW_REPO:-solar-einfach-gemacht/PylonWatch}"
VERSION="${PW_VERSION:-latest}"
INSTALL_DIR="${PW_DIR:-$HOME/pylontech}"
NO_SERVICE="${PW_NO_SERVICE:-0}"
BASE_URL="${PW_BASE_URL:-}"      # nur für Tests

say()  { printf '\n\033[1m%s\033[0m\n' "$*"; }
fail() { printf '\n\033[31mFEHLER: %s\033[0m\n' "$*" >&2; exit 1; }

say "PylonWatch wird installiert"

if [ "$(id -u)" -eq 0 ]; then
  fail "Bitte nicht als Benutzer 'root' und nicht mit 'sudo' starten. Starte den Befehl als normaler Benutzer, nach Bedarf fragt das Skript selbst nach dem Passwort."
fi

# --- 1. Welche Programmversion passt zu diesem Gerät? ---------------------------------------------
ARCH="${PW_ARCH:-$(uname -m)}"
BITS="${PW_LONG_BIT:-$(getconf LONG_BIT 2>/dev/null || echo 64)}"
case "$ARCH" in
  armv7l|armv8l) ASSET="PylonWatch-RaspberryPi-32bit.tar.gz" ;;
  aarch64|arm64)
    if [ "$BITS" = "32" ]; then ASSET="PylonWatch-RaspberryPi-32bit.tar.gz"; else ASSET="PylonWatch-RaspberryPi-64bit.tar.gz"; fi ;;
  x86_64|amd64)  ASSET="PylonWatch-Linux-PC-64bit.tar.gz" ;;
  *) fail "Dieser Gerätetyp ($ARCH) wird nicht unterstützt. Unterstützt sind Raspberry Pi 2, 3, 4, 5 und Zero 2 W (32 und 64 Bit) sowie Linux-PCs mit 64 Bit. Ein Raspberry Pi 1 oder Zero (erste Version) funktioniert nicht." ;;
esac
echo "Gerätetyp: $ARCH  ->  Paket: $ASSET"

# --- 2. Werkzeuge prüfen -------------------------------------------------------------------------
if command -v curl >/dev/null 2>&1; then
  download() { curl -fsSL --retry 3 -o "$2" "$1"; }
elif command -v wget >/dev/null 2>&1; then
  download() { wget -q -O "$2" "$1"; }
else
  fail "Weder 'curl' noch 'wget' ist installiert. Installiere curl mit:  sudo apt install -y curl   und starte danach den Befehl noch einmal."
fi
command -v tar >/dev/null 2>&1 || fail "Das Programm 'tar' fehlt. Installiere es mit:  sudo apt install -y tar"

# --- 3. Herunterladen und prüfen -----------------------------------------------------------------
if [ -n "$BASE_URL" ]; then URL_BASE="$BASE_URL"
elif [ "$VERSION" = "latest" ]; then URL_BASE="https://github.com/$REPO/releases/latest/download"
else URL_BASE="https://github.com/$REPO/releases/download/$VERSION"
fi

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

say "Lade $ASSET herunter ..."
download "$URL_BASE/$ASSET" "$TMP/$ASSET" || fail "Der Download hat nicht geklappt. Prüfe die Internetverbindung und ob es unter https://github.com/$REPO/releases eine veröffentlichte Version gibt."

if download "$URL_BASE/SHA256SUMS.txt" "$TMP/SHA256SUMS.txt" 2>/dev/null; then
  LINE="$(grep " $ASSET\$" "$TMP/SHA256SUMS.txt" || true)"
  [ -n "$LINE" ] || fail "Die Prüfsumme für $ASSET fehlt in SHA256SUMS.txt."
  ( cd "$TMP" && echo "$LINE" | sha256sum -c - >/dev/null ) || fail "Die Prüfsumme stimmt nicht. Die Datei ist beschädigt oder verändert. Nichts wurde installiert."
  echo "Prüfsumme stimmt."
else
  echo "Hinweis: Keine Prüfsummen-Datei gefunden, die Prüfung wird übersprungen."
fi

# --- 4. Alte Version anhalten und neue entpacken -----------------------------------------------
HAVE_SERVICE=0
if [ "$NO_SERVICE" != "1" ] && command -v systemctl >/dev/null 2>&1 && systemctl cat pylontech >/dev/null 2>&1; then
  HAVE_SERVICE=1
  say "Halte die laufende Version an ..."
  sudo systemctl stop pylontech || true
fi

mkdir -p "$INSTALL_DIR"
tar -xzf "$TMP/$ASSET" -C "$INSTALL_DIR"
chmod +x "$INSTALL_DIR/PylontechDeluxe"
NEWVER="$(cat "$INSTALL_DIR/VERSION.txt" 2>/dev/null || echo unbekannt)"
echo "Installiert in $INSTALL_DIR (Version $NEWVER). Einstellungen und Daten bleiben erhalten."

# --- 5. Autostart einrichten ---------------------------------------------------------------------
if [ "$NO_SERVICE" = "1" ] || ! command -v systemctl >/dev/null 2>&1; then
  say "Fertig (ohne Autostart)."
  echo "Starten:  $INSTALL_DIR/PylontechDeluxe"
  exit 0
fi

USERNAME="$(id -un)"
say "Richte den Autostart ein (es kann nach deinem Passwort gefragt werden) ..."
sudo usermod -aG dialout "$USERNAME"
sudo tee /etc/systemd/system/pylontech.service >/dev/null <<UNIT
[Unit]
Description=PylonWatch
After=network-online.target
Wants=network-online.target

[Service]
User=$USERNAME
WorkingDirectory=$INSTALL_DIR
ExecStart=$INSTALL_DIR/PylontechDeluxe
Restart=always
RestartSec=10

[Install]
WantedBy=multi-user.target
UNIT
sudo systemctl daemon-reload
sudo systemctl enable pylontech >/dev/null 2>&1
sudo systemctl restart pylontech

sleep 3
IP="$(hostname -I 2>/dev/null | awk '{print $1}')"
say "Fertig! PylonWatch läuft (Version $NEWVER)."
echo "Dashboard im Browser öffnen:   http://${IP:-<IP-Adresse-des-Geräts>}:5000"
echo "oder:                          http://$(hostname).local:5000"
echo
echo "Status prüfen:      sudo systemctl status pylontech --no-pager"
echo "Protokoll ansehen:  journalctl -u pylontech -n 40 --no-pager"
