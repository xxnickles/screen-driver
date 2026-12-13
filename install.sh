#!/bin/bash
set -e

APP_NAME="screenctl"
SHARE_DIR="$HOME/.local/share/$APP_NAME"
BIN_DIR="$HOME/.local/bin"
APPS_DIR="$HOME/.local/share/applications"
DESKTOP_FILE="$APPS_DIR/$APP_NAME.desktop"

echo "Publishing $APP_NAME..."
dotnet publish src/ScreenDriver -c Release -r linux-x64 --self-contained \
    -p:PublishSingleFile=true -p:PublishTrimmed=true -o ./publish

echo "Installing to $SHARE_DIR..."
mkdir -p "$SHARE_DIR"
rm -rf "$SHARE_DIR"/*
cp ./publish/ScreenDriver "$SHARE_DIR/$APP_NAME"
cp ./publish/libSkiaSharp.so "$SHARE_DIR/"
cp ./publish/libSystem.IO.Ports.Native.so "$SHARE_DIR/"
cp -r ./publish/themes "$SHARE_DIR/"
cp -r ./publish/icons "$SHARE_DIR/"

chmod +x "$SHARE_DIR/$APP_NAME"

echo "Creating symlink in $BIN_DIR..."
mkdir -p "$BIN_DIR"
ln -sf "$SHARE_DIR/$APP_NAME" "$BIN_DIR/$APP_NAME"

echo "Installing launcher entry to $DESKTOP_FILE..."
mkdir -p "$APPS_DIR"
cat > "$DESKTOP_FILE" <<DESKTOP
[Desktop Entry]
Type=Application
Name=ScreenDriver
GenericName=USB Screen Driver
Comment=Drive the USB system-monitor screen from the tray
Exec="$SHARE_DIR/$APP_NAME"
TryExec=$SHARE_DIR/$APP_NAME
Icon=$SHARE_DIR/icons/screendriver-connected.svg
Terminal=false
StartupNotify=false
Categories=System;Monitor;
Keywords=screen;usb;monitor;tray;
DESKTOP

if command -v desktop-file-validate >/dev/null; then
    desktop-file-validate "$DESKTOP_FILE" || echo "WARNING: $DESKTOP_FILE did not validate."
fi
if command -v update-desktop-database >/dev/null; then
    update-desktop-database "$APPS_DIR" || true
fi
if command -v kbuildsycoca6 >/dev/null; then
    kbuildsycoca6 >/dev/null 2>&1 || true
fi

if ! echo "$PATH" | grep -q "$BIN_DIR"; then
    echo ""
    echo "WARNING: $BIN_DIR is not in your PATH."
    echo "Add this to your ~/.bashrc or ~/.zshrc:"
    echo "  export PATH=\"\$HOME/.local/bin:\$PATH\""
fi

echo ""
echo "Done. Run '$APP_NAME' from a terminal, or launch ScreenDriver from the application menu."
