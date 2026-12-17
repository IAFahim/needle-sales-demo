#!/usr/bin/env bash
set -euo pipefail

assets=${SOLER_REALTIME_HOME:-${HOME}/.local/share/fish-realtime-local}
fetcher=${HF_BIN:-hf}
export HF_HUB_DISABLE_TELEMETRY=1

voice_repo=rhasspy/piper-voices
voice_revision=614fc090ceb399b07c52e6c9e4c8cc6523a44b9f
voice_dir=en/en_US/lessac/medium
mkdir -p "$assets/voices"
for suffix in onnx onnx.json; do
    name=en_US-lessac-medium.$suffix
    curl --fail --silent --show-error --location --retry 3 \
        "https://huggingface.co/$voice_repo/resolve/$voice_revision/$voice_dir/$name" \
        --output "$assets/voices/$name.part"
    mv "$assets/voices/$name.part" "$assets/voices/$name"
done

if [[ ${SOLER_TURN_ENGINE:-silero} == silero ]]; then
    name=silero_vad_v6.onnx
    curl --fail --silent --show-error --location --retry 3 \
        "https://raw.githubusercontent.com/SYSTRAN/faster-whisper/v1.2.1/faster_whisper/assets/$name" \
        --output "$assets/$name.part"
    (cd "$assets" && echo "4cbf549b8326f60f80f2536d9eefeb450a9abe83365a098031c89719f1be17d2  $name.part" | sha256sum --check)
    mv "$assets/$name.part" "$assets/$name"
    exit 0
fi

"$fetcher" download fishaudio/realtime1-mini-atd \
    --revision 3fd38d6f911f669452215168e4f97811acee70f7 --local-dir "$assets/atd"
(cd "$assets/atd" && sha256sum --check SHA256SUMS)
