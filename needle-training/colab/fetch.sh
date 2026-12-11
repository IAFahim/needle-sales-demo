#!/usr/bin/env bash
set -euo pipefail
session=$1
name=$2
dest=$3
key=${COLAB_KEY:-$HOME/.ssh/id_ed25519_colab}
adapter="needle-sales-${name#needle-}-lora.safetensors"
put() {
  ssh -i "$key" -o IdentitiesOnly=yes -o "ProxyCommand=colab ssh --proxy-mode -s $session -i $key" \
    -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null -o LogLevel=ERROR -o ServerAliveInterval=20 \
    root@colab-runtime "$@"
}
run() {
  local rc=0
  for _ in 1 2 3; do
    put "$@" < /dev/null && return 0 || rc=$?
    [ "$rc" -eq 255 ] || return "$rc"
    sleep 10
  done
  return "$rc"
}
mkdir -p "$dest"
run "grep -q '^$name end rc=0' /content/run/chain.log"
put "cd /content/run && tar -cf - $adapter $name-train.log chain.log" < /dev/null | tar -C "$dest" -xf -
put "cd /content/run && sha256sum $adapter" < /dev/null > "$dest/.$adapter.sha256"
(cd "$dest" && sha256sum -c ".$adapter.sha256")
mv "$dest/.$adapter.sha256" "$dest/$adapter.sha256"
run "touch /content/run/$name.fetched"
echo "fetched $name into $dest"
