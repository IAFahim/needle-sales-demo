# Synthetic data only

- `needle/train-70.jsonl`: the 70 input rows used for the 14-step local Needle run.
- `needle/dev-35.jsonl`: separately frozen development comparison.
- `needle/holdout-62.json`: the independently authored test cohort, kept away from training. The two CLI start states give 124 observations, not 124 independent phrases. Once used to tune, retire this cohort and freeze a different one.
- The other Needle files preserve the earlier synthetic corpus and candidate exports for reproduction. Keep these historical splits distinct from the 70/35/62 split.
- `whistle-pilot`: earlier synthetic audio training/validation/test partitions. These were prepared but **not used to train Whistle**.
- `legacy-acoustic`: earlier generated synthetic audio plus its label manifest.
- `acoustic-A-B`, `acoustic-C`, and `acoustic-D`: regenerated synthetic breaker cases from the shipped generator. Distortion, voice generation and WAV file checksums are documented by their manifests. Unless the manifest hash matches a cited prior receipt, treat it as a reconstruction of the suite, not bit-for-bit the previous recording batch.

No customer records, real call recordings, third-party weight archives, rejected adapter binary, or compiled binaries are included. Keep the speech and training experiments offline.
