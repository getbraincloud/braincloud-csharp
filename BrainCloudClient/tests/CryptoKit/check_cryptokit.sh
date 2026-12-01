#!/bin/bash
# Checks direct connect's ChaCha20-Poly1305 in each kind of build against the library's own: which
# implementation each build uses, whether the library's own is compiled in, and that the datagrams match.
#   Unity Mac player: Plugins/macOS/BrainCloudDirectCrypto.bundle, x86_64 under Mono and arm64 under .NET
#   Godot and .NET (8 and the newest installed): the runtime's own, CryptoKit on this Mac
# Needs a Mac with Mono, the .NET SDK and the .NET 8 runtime. Run it after build_cryptokit_bundle.sh.
# usage: check_cryptokit.sh [cases]
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
ASSETS="$HERE/../../Assets"
INTERNAL="$ASSETS/BrainCloud/Client/BrainCloud/Internal"
PLUGIN="$ASSETS/Plugins/macOS/BrainCloudDirectCrypto.bundle/Contents/MacOS/BrainCloudDirectCrypto"
CASES="${1:-3000}"
CIPHER_FILES=("$INTERNAL/DirectPacket.cs" "$INTERNAL/ChaCha20Poly1305.cs" "$INTERNAL/AppleChaCha20Poly1305.cs" "$INTERNAL/RuntimeChaCha20Poly1305.cs")
SOURCES=("${CIPHER_FILES[@]}" "$INTERNAL/Sha256.cs" "$HERE/CryptoKitCheck.cs")
ENCRYPTION=BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION
LATEST="net$(dotnet --version | cut -d. -f1).0"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

echo "== Cipher selection block identical in ${#CIPHER_FILES[@]} files"
for FILE in "${CIPHER_FILES[@]}"; do
  sed -n '/BEGIN cipher selection/,/END cipher selection/p' "$FILE" | tr -d '\r' | shasum
done | sort -u | awk 'END { if (NR != 1) { print "FAIL: the blocks differ"; exit 1 } print "PASS" }'

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

build_mono() { # name, defines
  mkdir -p "$WORK/$1"
  mcs -nologo -warnaserror+ -r:System.Core "-define:$2" "-out:$WORK/$1/check.exe" "${SOURCES[@]}"
}

build_net() { # name, target framework, defines
  mkdir -p "$WORK/$1"
  {
    echo '<Project Sdk="Microsoft.NET.Sdk">'
    echo "  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>$2</TargetFramework><LangVersion>7.3</LangVersion>"
    echo "    <Nullable>disable</Nullable><ImplicitUsings>disable</ImplicitUsings><EnableDefaultCompileItems>false</EnableDefaultCompileItems>"
    echo "    <TreatWarningsAsErrors>true</TreatWarningsAsErrors><DefineConstants>$3</DefineConstants><OutDir>$WORK/$1/out/</OutDir></PropertyGroup>"
    echo '  <ItemGroup>'
    for SOURCE in "${SOURCES[@]}"; do echo "    <Compile Include=\"$SOURCE\" />"; done
    echo '  </ItemGroup>'
    echo '</Project>'
  } > "$WORK/$1/check.csproj"
  dotnet build -nologo -v quiet -clp:ErrorsOnly "$WORK/$1/check.csproj" | grep -E "error|warning" || true; [[ -f "$WORK/$1/out/check.dll" ]]
}

run_net() { # name, arguments...
  local NAME="$1"; shift
  echo "== $NAME"
  dotnet "$WORK/$NAME/out/check.dll" "$@"
}

build_mono managed "$ENCRYPTION"
echo "== Managed build: $CASES cases"
mono "$WORK/managed/check.exe" gen "$WORK/cases.txt" "$CASES"

build_mono unity-mac "$ENCRYPTION;UNITY_STANDALONE_OSX"
cp "$PLUGIN" "$WORK/unity-mac/libBrainCloudDirectCrypto.dylib"
echo "== Unity Mac player, x86_64 (Mono)"
(cd "$WORK/unity-mac" && DYLD_LIBRARY_PATH="$WORK/unity-mac" mono check.exe verify "$WORK/cases.txt" AppleChaCha20Poly1305 absent)

build_mono unity-mac-missing "$ENCRYPTION;UNITY_STANDALONE_OSX"
echo "== Unity Mac player without the plugin"
(cd "$WORK/unity-mac-missing" && mono check.exe missing)

build_mono no-encryption "UNITY_STANDALONE_OSX"
echo "== Build without BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION"
(cd "$WORK/no-encryption" && mono check.exe none)

build_net unity-mac-arm64 "$LATEST" "$ENCRYPTION;UNITY_STANDALONE_OSX"
cp "$PLUGIN" "$WORK/unity-mac-arm64/out/libBrainCloudDirectCrypto.dylib"
run_net unity-mac-arm64 verify "$WORK/cases.txt" AppleChaCha20Poly1305 absent

# Godot and .NET: what each build compiles; all run here on macOS, where the runtime has CryptoKit's
build_net godot-macos-net8 net8.0 "$ENCRYPTION;GODOT;GODOT_MACOS"
run_net godot-macos-net8 verify "$WORK/cases.txt" RuntimeChaCha20Poly1305 absent
build_net godot-macos-latest "$LATEST" "$ENCRYPTION;GODOT;GODOT_MACOS"
run_net godot-macos-latest verify "$WORK/cases.txt" RuntimeChaCha20Poly1305 absent
build_net godot-ios-net8 net8.0 "$ENCRYPTION;GODOT;GODOT_IOS"
run_net godot-ios-net8 verify "$WORK/cases.txt" RuntimeChaCha20Poly1305 compiled
build_net godot-ios-latest "$LATEST" "$ENCRYPTION;GODOT;GODOT_IOS"
run_net godot-ios-latest verify "$WORK/cases.txt" RuntimeChaCha20Poly1305 absent
build_net dotnet-net8 net8.0 "$ENCRYPTION"
run_net dotnet-net8 verify "$WORK/cases.txt" RuntimeChaCha20Poly1305 compiled
build_net dotnet-os-only net8.0 "$ENCRYPTION;BRAINCLOUD_DIRECT_CONNECT_OS_ENCRYPTION_ONLY"
run_net dotnet-os-only verify "$WORK/cases.txt" RuntimeChaCha20Poly1305 absent
