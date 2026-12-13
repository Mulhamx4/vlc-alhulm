#!/usr/bin/env bash
# Makes the clips the UI checks in this folder play, next to the scripts (they are not kept in git).
# Usage: tools/verify/make_media.sh [path to ffmpeg]   (default: ffmpeg on PATH)
set -euo pipefail
F="${1:-ffmpeg}"
cd "$(dirname "$0")"
mkdir -p y5 y10/solo y10/subbed y10/song y10/dual
"$F" -v error -y -f lavfi -i testsrc=duration=90:size=1280x720:rate=30 -f lavfi -i "sine=frequency=330:duration=90" \
     -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest n3-90s.mp4
"$F" -v error -y -i n3-90s.mp4 -t 6 -c copy y5/clip-one.mp4
"$F" -v error -y -ss 40 -i n3-90s.mp4 -t 6 -c copy y5/clip-two.mp4
cp n3-90s.mp4 y10/solo/clip.mp4
cp n3-90s.mp4 y10/subbed/clip.mp4
printf '1\r\n00:00:00,000 --> 00:00:30,000\r\nHello subtitle\r\n' > y10/subbed/clip.srt
"$F" -v error -y -f lavfi -i "sine=frequency=440:duration=20" y10/song/tone.mp3
"$F" -v error -y -i n3-90s.mp4 -f lavfi -i "sine=frequency=550:duration=90" -map 0:v -map 0:a -map 1:a -c:v copy -c:a aac -shortest y10/dual/clip.mkv
echo "media ready in $(pwd)"
