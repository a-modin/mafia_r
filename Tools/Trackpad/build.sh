#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
clang -isysroot "${SDKROOT:-$(xcrun --sdk macosx15.4 --show-sdk-path)}" -dynamiclib -fobjc-arc -arch arm64 -arch x86_64 -mmacosx-version-min=11.0 \
    -framework AppKit Tools/Trackpad/ViewportGestures.m -o Assets/Plugins/macOS/libCityTrackpad.dylib
codesign --force --sign - Assets/Plugins/macOS/libCityTrackpad.dylib
