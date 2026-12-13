#!/usr/bin/env bash
set -euo pipefail
cd /content/run
command -v uv > /dev/null || pip install -q uv
[ -x /content/venv/bin/python ] || uv venv -q -p 3.11 /content/venv
uv pip install -q -p /content/venv/bin/python -r requirements.txt
gzip -dc needle-train.jsonl.gz > needle-train.jsonl
sha256sum -c inputs.sha256
/content/venv/bin/python - <<'EOF'
import hashlib, jax
from needle.model import tokenizer
tokenizer.get_tokenizer()
digest = hashlib.sha256(open(tokenizer.TOKENIZER_PREFIX + ".model", "rb").read()).hexdigest()
assert digest == "97dfd5666620b19875deba9e55953d312364e7763bd08bee428b94f1b9491b25", digest
devices = jax.devices()
assert devices[0].platform == "gpu", devices
print("jax", jax.__version__, devices)
EOF
