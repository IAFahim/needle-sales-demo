from pathlib import Path
import sys
import jax.numpy as jnp
from cactus.model.architecture import ConfidenceHead, effective_kv_window
from cactus.model.checkpoints import read_adapter
from cactus.model.export import read_tokenizer_blob, write_export
from cactus.model.finetune import merge_lora
from cactus.model.quantize import WEIGHT_BITS
from cactus.model.run import load_checkpoint

base, shipped, out, *adapter = map(Path, sys.argv[1:])
params, config = load_checkpoint(base)
if adapter:
    a = read_adapter(adapter[0])
    matrices = {tuple(key.split("/")): {name: jnp.asarray(v) for name, v in group.items()} for key, group in a["lora"].items()}
    params = merge_lora(params, matrices, a["scale"])
params.pop(ConfidenceHead.key, None)
print(write_export(params, config, out, bits=WEIGHT_BITS, tokenizer=read_tokenizer_blob(shipped), kv_window=effective_kv_window(config)))
