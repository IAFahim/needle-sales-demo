# run2

- `needle-sales-lora.safetensors`: the LoRA adapter (sha256 c5334a7f...).
- `needle3-sales-run2.cact`: needle3.cact with the adapter merged at the shipped 2-bit widths and the shipped
  confidence head (sha256 0468b947975e6207d805281ef574fb2cbffa7a9705dde5256267be50e9126306). Run it in the voice app
  with `SALESVOICE_NEEDLE_SHA256` set to that hash.
- `train.jsonl`: the 800 rendered training lines; `train.log`: the trainer's log.

Scores are in `../../results/README.md`: no measurable change from needle3.cact.
