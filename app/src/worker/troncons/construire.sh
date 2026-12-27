#!/bin/sh
# Refait app/src/worker/troncons.wasm (à commiter) après un changement de troncons.c. Il faut clang et lld (wasm32) 18.
# Ne pas changer de zlib : ses octets doivent rester ceux du zlib de Java et de Windows.
set -e
cd "$(dirname "$0")"
dossier="${TMPDIR:-/tmp}/cloudex-troncons"
mkdir -p "$dossier"
archive="$dossier/zlib-1.3.1.tar.gz"
[ -f "$archive" ] || curl -fsSL -o "$archive" https://github.com/madler/zlib/releases/download/v1.3.1/zlib-1.3.1.tar.gz
echo "9a93b2b7dfdac77ceba5a558a580e74667dd6fede4585b91eefb60f03b72df23  $archive" | sha256sum -c -
tar -xzf "$archive" -C "$dossier"
z="$dossier/zlib-1.3.1"
"${CLANG:-clang}" --target=wasm32 -O3 -mbulk-memory -nostdlib -ffreestanding -DZ_SOLO -DHAVE_MEMCPY \
  -Dmemcpy=__builtin_memcpy -Dmemset=__builtin_memset -Dmemcmp=__builtin_memcmp -I"$z" \
  troncons.c "$z/deflate.c" "$z/trees.c" "$z/inflate.c" "$z/inftrees.c" "$z/inffast.c" "$z/adler32.c" \
  -Wl,--no-entry -Wl,--export=__heap_base -Wl,--strip-all -o ../troncons.wasm
