#!/bin/sh
# Crea MOV de prueba de varios tipos en ./samples (necesita ffmpeg en el PATH)
set -e
mkdir -p samples && cd samples
tag="setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709:range=tv"
ffmpeg -v error -y -f lavfi -i "testsrc2=s=1280x720:r=30:d=3,$tag" -f lavfi -i "sine=f=440:d=3:sample_rate=48000" -c:v libx264 -pix_fmt yuv420p -c:a pcm_s24le h264_pcm24.mov
ffmpeg -v error -y -f lavfi -i "testsrc2=s=1280x720:r=24000/1001:d=3,$tag" -f lavfi -i "sine=f=300:d=3" -c:v prores_ks -profile:v 3 -pix_fmt yuv422p10le -c:a pcm_s16le prores422hq.mov
ffmpeg -v error -y -f lavfi -i "testsrc2=s=1280x720:r=30:d=2" -c:v prores_ks -profile:v 4 -pix_fmt yuva444p10le prores4444.mov
ffmpeg -v error -y -f lavfi -i "testsrc2=s=640x360:r=25:d=3,format=argb" -c:v qtrle animation_argb.mov
ffmpeg -v error -y -f lavfi -i "testsrc2=s=640x360:r=25:d=3,format=rgb24" -c:v qtrle animation_rgb24.mov
ffmpeg -v error -y -f lavfi -i "testsrc2=s=640x360:r=30:d=2" -c:v rawvideo -pix_fmt uyvy422 uncompressed_uyvy.mov
ffmpeg -v error -y -f lavfi -i "testsrc2=s=640x360:r=30:d=2" -c:v png png.mov
ffmpeg -v error -y -f lavfi -i "testsrc2=s=640x360:r=30:d=2" -c:v mjpeg -q:v 2 -pix_fmt yuvj422p mjpeg.mov
ffmpeg -v error -y -f lavfi -i "testsrc2=s=1280x720:r=30:d=3" -f lavfi -i "sine=d=3" -c:v libx265 -pix_fmt yuv420p10le -x265-params log-level=error -c:a aac hevc10.mov
# H.264 1080p con ruido y mucho bitrate (como un MOV de cámara): el modo web debe bajarlo al límite
ffmpeg -v error -y -f lavfi -i "testsrc2=s=1920x1080:r=30:d=4,noise=alls=25:allf=t,$tag" -f lavfi -i "sine=d=4" -c:v libx264 -crf 8 -pix_fmt yuv420p -c:a pcm_s16le h264_alto_bitrate.mov
# HDR HLG 10 bits (como un video de iPhone): el modo web debe pasarlo a SDR
ffmpeg -v error -y -f lavfi -i "testsrc2=s=1920x1080:r=30:d=3,format=yuv420p10le,setparams=color_primaries=bt2020:color_trc=arib-std-b67:colorspace=bt2020nc:range=tv" -f lavfi -i "sine=d=3" -c:v libx265 -x265-params log-level=error -pix_fmt yuv420p10le -c:a aac iphone_hdr_hlg.mov
# H.264 ligero y SDR: el modo web debe copiarlo tal cual
ffmpeg -v error -y -f lavfi -i "testsrc2=s=1280x720:r=30:d=3,$tag" -f lavfi -i "sine=d=3" -c:v libx264 -b:v 4M -pix_fmt yuv420p -c:a aac h264_ligero.mov
echo "Listo: $(ls | wc -l) archivos en samples/"
