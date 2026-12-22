BINARY_DIRECTORY=~/.local/bin
BINARY_FILE="$BINARY_DIRECTORY/stanley"
mkdir -p ~/.local/bin
echo "Downloading latest release"
curl -L -o $BINARY_FILE  https://github.com/Agrabski/Stanley/releases/download/nightly/Stanley-linux-nightly.AppImage

chmod +x "$BINARY_FILE"
echo "Download done, creating shortcut"

mkdir -p ~/.local/share/applications
cat > ~/.local/share/applications/stanley.desktop <<EOF
[Desktop Entry]
Type=Application
Name=Stanley
Comment=Quickly make comics
Exec=$BINARY_FILE %f
Icon=applications-graphics
Terminal=false
Categories=Graphics;
MimeType=application/x-stanley-assets;
EOF

# So that double-clicking a .stpack file opens Stanley. The type goes by what's in the file
# too: a zip whose first entry is stanley-assets.json (docs/asset-packs.md, 10.4).
mkdir -p ~/.local/share/mime/packages
cat > ~/.local/share/mime/packages/stanley.xml <<'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<mime-info xmlns="http://www.freedesktop.org/standards/shared-mime-info">
  <mime-type type="application/x-stanley-assets">
    <comment>Stanley assets</comment>
    <sub-class-of type="application/zip"/>
    <generic-icon name="package-x-generic"/>
    <magic priority="70">
      <match type="string" value="PK\003\004" offset="0">
        <match type="string" value="stanley-assets.json" offset="30"/>
      </match>
    </magic>
    <glob pattern="*.stpack"/>
  </mime-type>
</mime-info>
EOF
update-mime-database ~/.local/share/mime 2>/dev/null || true
update-desktop-database ~/.local/share/applications 2>/dev/null || true

echo "Instalation complete, Stanley is now available from your launch menu"

if ! command -v stanley >/dev/null 2>&1; then
    echo "Stanley is not on PATH. Add ~/.local/bin to your path to use it from the command line"
else
    echo "You can also invoke it from your command line"
fi

