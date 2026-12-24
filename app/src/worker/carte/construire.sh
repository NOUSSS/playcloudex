#!/bin/sh
# Refait app/src/worker/carte.wasm (à commiter) après un changement de src/lib.rs.
# Il faut Rust et sa cible : rustup target add wasm32-unknown-unknown
set -e
cd "$(dirname "$0")"
sortie="${CARGO_TARGET_DIR:-${TMPDIR:-/tmp}/cloudex-carte}"
RUSTFLAGS="-C target-feature=+simd128 --remap-path-prefix=$HOME=/" cargo build --release --locked --target wasm32-unknown-unknown --target-dir "$sortie"
cp "$sortie/wasm32-unknown-unknown/release/carte.wasm" ../carte.wasm
