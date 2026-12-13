#!/usr/bin/env bash
set -u
session=$1
name=$2
dest=${CKPT_ROOT:-$HOME/train/colab/ckpt}/$name
key=${COLAB_KEY:-$HOME/.ssh/id_ed25519_colab}
adapter="needle-sales-${name#needle-}-lora.safetensors"
put() {
  timeout 600 ssh -i "$key" -o IdentitiesOnly=yes -o "ProxyCommand=colab ssh --proxy-mode -s $session -i $key" \
    -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null -o LogLevel=ERROR -o ServerAliveInterval=20 \
    root@colab-runtime "$@" < /dev/null
}
mkdir -p "$dest"
touch "$dest/SHA256SUMS"
misses=0
ended=0
while true; do
  if ! sums=$(put "cut -c1-8 /proc/sys/kernel/random/boot_id; cd /content/run && sha256sum ckpt-$name/step-*.npz $adapter 2> /dev/null; grep '^$name ' chain.log 2> /dev/null | tail -1; true"); then
    misses=$((misses+1))
    [ $misses -ge 10 ] && { echo "$(date +%H:%M) runtime unreachable 10 times in a row, sync stops"; exit 1; }
    sleep 60
    continue
  fi
  misses=0
  boot=$(printf '%s\n' "$sums" | head -1)
  while read -r sha path; do
    [ -n "$path" ] || continue
    file=$(basename "$path")
    grep -qx "$sha  $file" "$dest/SHA256SUMS" && continue
    if put "cat /content/run/$path" > "$dest/.$file.part" && [ "$(sha256sum < "$dest/.$file.part" | cut -d' ' -f1)" = "$sha" ]; then
      mv "$dest/.$file.part" "$dest/$file"
      echo "$sha  $file" >> "$dest/SHA256SUMS"
      echo "$(date +%H:%M) copied $file"
    else
      rm -f "$dest/.$file.part"
      echo "$(date +%H:%M) copy of $file failed its sha256 check, retrying"
    fi
  done < <(printf '%s\n' "$sums" | grep -E '^[0-9a-f]{64}  ')
  if [ -n "$boot" ]; then
    put "cat /content/run/$name-train.log" > "$dest/.log.part" 2> /dev/null && mv "$dest/.log.part" "$dest/train-$boot.log"
  fi
  [ "$ended" = 1 ] && { echo "$(date +%H:%M) run ended, last copy done"; exit 0; }
  case "$(printf '%s\n' "$sums" | tail -1)" in
    "$name end"*) ended=1; continue ;;
  esac
  sleep 60
done
