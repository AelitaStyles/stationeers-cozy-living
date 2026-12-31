#!/usr/bin/env bash
# Copyright (c) 2026 Aelita Styles
# SPDX-License-Identifier: MIT
#
# Reproducible vendor build script for Cozy Living's minimal LGPL-2.1+ win64
# FFmpeg shared libraries and MIT-licensed cozy_tv_bridge.dll shim.
#
# Prerequisites (Arch / CachyOS):
#   sudo pacman -S mingw-w64-gcc nasm make pkgconf curl gzip
# Prerequisites (Debian / Ubuntu):
#   sudo apt install gcc-mingw-w64-x86-64 nasm make pkg-config curl gzip
#
# Usage:
#   ./Native/build_ffmpeg_win64.sh [--bridge-only] [--test-probe]
#
# Environment overrides:
#   FFMPEG_VERSION   Pinned FFmpeg version (default: 7.1.1)
#   BUILD_DIR        Scratch build directory (default: /tmp/cozy-living-ffmpeg-build)

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
OUT_DIR="${PROJECT_DIR}/Assets/Native/win-x64"

FFMPEG_VERSION="${FFMPEG_VERSION:-7.1.1}"
FFMPEG_TARBALL="ffmpeg-${FFMPEG_VERSION}.tar.xz"
FFMPEG_URL="https://ffmpeg.org/releases/${FFMPEG_TARBALL}"
BUILD_DIR="${BUILD_DIR:-/tmp/cozy-living-ffmpeg-build}"
SRC_DIR="${BUILD_DIR}/ffmpeg-${FFMPEG_VERSION}"
STAGE_DIR="${BUILD_DIR}/stage-${FFMPEG_VERSION}"

BUILD_TEST_PROBE=0
BRIDGE_ONLY=0
for arg in "$@"; do
	case "$arg" in
		--test-probe) BUILD_TEST_PROBE=1 ;;
		--bridge-only) BRIDGE_ONLY=1 ;;
		-h|--help)
			sed -n '2,20p' "$0"
			exit 0
			;;
		*)
			echo "Unknown argument: $arg" >&2
			exit 1
			;;
	esac
done

for tool in x86_64-w64-mingw32-gcc x86_64-w64-mingw32-strip x86_64-w64-mingw32-objdump nasm make curl tar gzip; do
	if ! command -v "$tool" >/dev/null 2>&1; then
		echo "Missing required tool: $tool" >&2
		exit 1
	fi
done

mkdir -p "${BUILD_DIR}" "${OUT_DIR}"

if [ "${BRIDGE_ONLY}" -eq 0 ]; then
	TARBALL_PATH="${BUILD_DIR}/${FFMPEG_TARBALL}"
	if [ ! -f "${TARBALL_PATH}" ]; then
		echo "==> Downloading ${FFMPEG_URL}"
		curl -fL --retry 3 -o "${TARBALL_PATH}.tmp" "${FFMPEG_URL}"
		mv -f "${TARBALL_PATH}.tmp" "${TARBALL_PATH}"
	fi

	if [ ! -d "${SRC_DIR}" ]; then
		echo "==> Extracting ${FFMPEG_TARBALL}"
		tar -xf "${TARBALL_PATH}" -C "${BUILD_DIR}"
	fi

	echo "==> Configuring minimal LGPL-2.1+ win64 FFmpeg ${FFMPEG_VERSION}"
	rm -rf "${STAGE_DIR}"
	mkdir -p "${STAGE_DIR}"

	pushd "${SRC_DIR}" >/dev/null
	make distclean >/dev/null 2>&1 || true

	./configure \
		--prefix="${STAGE_DIR}" \
		--arch=x86_64 \
		--target-os=mingw32 \
		--cross-prefix=x86_64-w64-mingw32- \
		--disable-gpl \
		--disable-nonfree \
		--disable-static \
		--enable-shared \
		--disable-programs \
		--disable-doc \
		--disable-debug \
		--disable-avdevice \
		--disable-avfilter \
		--disable-postproc \
		--disable-everything \
		--disable-autodetect \
		--disable-hwaccels \
		--enable-network \
		--enable-schannel \
		--enable-protocol=http,https,tls,tcp,crypto \
		--enable-demuxer=mov,matroska,hls,mpegts,mp3,ogg \
		--enable-parser=h264,hevc,aac,vp8,vp9,opus,vorbis,mpegaudio \
		--enable-bsf=h264_mp4toannexb,hevc_mp4toannexb,aac_adtstoasc \
		--enable-decoder=h264,hevc,vp8,vp9,aac,mp3,opus,vorbis \
		--extra-ldflags="-static-libgcc" \
		--extra-libs="-Wl,-Bstatic -lwinpthread -Wl,-Bdynamic"

	echo "==> Building FFmpeg (${FFMPEG_VERSION}) with $(nproc) jobs"
	make -j"$(nproc)"
	make install
	popd >/dev/null
elif [ ! -d "${STAGE_DIR}/include" ]; then
	echo "ERROR: --bridge-only requires an existing FFmpeg stage at ${STAGE_DIR}." >&2
	exit 1
fi

echo "==> Building cozy_tv_bridge.dll"
x86_64-w64-mingw32-gcc -O2 -Wall -Wextra -shared \
	"${SCRIPT_DIR}/cozy_tv_bridge.c" \
	-I"${STAGE_DIR}/include" \
	-L"${STAGE_DIR}/lib" \
	-lavformat -lavcodec -lavutil -lswscale -lswresample \
	-static-libgcc -Wl,-Bstatic -lwinpthread -Wl,-Bdynamic \
	-o "${STAGE_DIR}/bin/cozy_tv_bridge.dll"

echo "==> Stripping and auditing DLL imports"
DLLS=()
for pattern in "avutil-*.dll" "swresample-*.dll" "swscale-*.dll" "avcodec-*.dll" "avformat-*.dll" "cozy_tv_bridge.dll"; do
	matches=( "${STAGE_DIR}/bin"/${pattern} )
	if [ ! -f "${matches[0]}" ]; then
		echo "Expected DLL matching ${pattern} was not produced." >&2
		exit 1
	fi
	DLLS+=( "${matches[0]}" )
done

for dll in "${DLLS[@]}"; do
	x86_64-w64-mingw32-strip --strip-unneeded "$dll"
	imports="$(x86_64-w64-mingw32-objdump -p "$dll" | awk '/DLL Name:/ {print $3}')"
	if echo "$imports" | grep -qiE 'libwinpthread|libgcc|libstdc\+\+'; then
		echo "ERROR: $(basename "$dll") has forbidden MinGW runtime dependency:" >&2
		echo "$imports" >&2
		exit 1
	fi
	echo "  $(basename "$dll"): $(echo "$imports" | tr '\n' ' ')"
done

echo "==> Packaging compressed DLLs into ${OUT_DIR}"
rm -f "${OUT_DIR}"/*.dll.gz "${OUT_DIR}/LICENSE.FFmpeg.LGPLv2.1.txt"
cp "${SRC_DIR}/COPYING.LGPLv2.1" "${OUT_DIR}/LICENSE.FFmpeg.LGPLv2.1.txt"

TOTAL_RAW=0
TOTAL_GZ=0
for dll in "${DLLS[@]}"; do
	name="$(basename "$dll")"
	gz_path="${OUT_DIR}/${name}.gz"
	gzip -9 -n -c "$dll" > "${gz_path}"
	raw_sz="$(stat -c%s "$dll")"
	gz_sz="$(stat -c%s "$gz_path")"
	TOTAL_RAW=$((TOTAL_RAW + raw_sz))
	TOTAL_GZ=$((TOTAL_GZ + gz_sz))
	printf "  %-24s raw=%6d KB   gz=%6d KB\n" "$name" $((raw_sz / 1024)) $((gz_sz / 1024))
done

printf "==> Total: raw=%d KB, gzip=%d KB\n" $((TOTAL_RAW / 1024)) $((TOTAL_GZ / 1024))

if [ "${BUILD_TEST_PROBE}" -eq 1 ]; then
	echo "==> Building test_probe.exe in ${STAGE_DIR}/bin"
	cat > "${BUILD_DIR}/test_probe.c" <<'EOF'
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
#include <string.h>
#include <math.h>
#include <windows.h>

typedef void* (*fn_open)(const char*, int, int, int, char*, int);
typedef void  (*fn_close)(void*);
typedef int   (*fn_vinfo)(void*, int*, int*, double*);
typedef int   (*fn_ainfo)(void*, int*, int*);
typedef int   (*fn_step)(void*, uint8_t*, int, int*, double*, float*, int, int*, char*, int);

int main(int argc, char** argv) {
	if (argc < 2) { fprintf(stderr, "Usage: test_probe.exe <url>\n"); return 2; }
	HMODULE h = LoadLibraryA("cozy_tv_bridge.dll");
	if (!h) { fprintf(stderr, "LoadLibrary failed: %lu\n", GetLastError()); return 1; }
	fn_open  p_open  = (fn_open)GetProcAddress(h, "cozy_tv_open");
	fn_close p_close = (fn_close)GetProcAddress(h, "cozy_tv_close");
	fn_vinfo p_vinfo = (fn_vinfo)GetProcAddress(h, "cozy_tv_get_video_info");
	fn_ainfo p_ainfo = (fn_ainfo)GetProcAddress(h, "cozy_tv_get_audio_info");
	fn_step  p_step  = (fn_step)GetProcAddress(h, "cozy_tv_read_step");

	char err[256] = {0};
	int audio_only = (argc >= 3 && strcmp(argv[2], "--audio") == 0);
	void* ctx = p_open(argv[1], audio_only ? 0 : 854, audio_only ? 0 : 480, 44100, err, sizeof(err));
	if (!ctx) { fprintf(stderr, "open failed: %s\n", err); return 1; }

	int w = 0, ht = 0, sr = 0, ch = 0;
	double fps = 0.0;
	p_vinfo(ctx, &w, &ht, &fps);
	p_ainfo(ctx, &sr, &ch);
	printf("OPENED: video=%dx%d @ %.2f fps, audio=%d Hz %d ch\n", w, ht, fps, sr, ch);

	int vbytes = w * ht * 4;
	uint8_t* vbuf = vbytes > 0 ? (uint8_t*)malloc((size_t)vbytes) : NULL;
	float* abuf = (float*)malloc(65536 * sizeof(float));

	int vframes = 0, total_afloats = 0, nonzero_px = 0;
	float apeak = 0.0f;
	for (int i = 0; i < 400 && ((audio_only || vframes < 10) && total_afloats < 16000); i++) {
		int got_v = 0, afloats = 0;
		double vpts = -1.0;
		int r = p_step(ctx, vbuf, vbytes, &got_v, &vpts, abuf, 65536, &afloats, err, sizeof(err));
		if (r <= 0) { printf("step returned %d (%s)\n", r, err); break; }
		if (got_v && vbuf) {
			vframes++;
			for (int p = 0; p < vbytes; p += 16) {
				if (vbuf[p] != 0 || vbuf[p+1] != 0 || vbuf[p+2] != 0) nonzero_px++;
			}
		}
		if (afloats > 0) {
			total_afloats += afloats;
			for (int s = 0; s < afloats; s++) {
				float v = fabsf(abuf[s]);
				if (v > apeak) apeak = v;
			}
		}
	}
	printf("DECODED: vframes=%d (nonzero_samples=%d), audio_floats=%d (peak=%.4f)\n",
		vframes, nonzero_px, total_afloats, apeak);

	free(vbuf);
	free(abuf);
	p_close(ctx);
	return (audio_only ? (total_afloats > 0) : (vframes > 0)) ? 0 : 1;
}
EOF
	x86_64-w64-mingw32-gcc -O2 "${BUILD_DIR}/test_probe.c" -lm -o "${STAGE_DIR}/bin/test_probe.exe"
	echo "  Built: ${STAGE_DIR}/bin/test_probe.exe"
fi

echo "==> Done."
