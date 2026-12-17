"""Fetch pinned public ASR weights for an isolated inference host."""
import argparse
import hashlib
from pathlib import Path
import subprocess

COHERE_FILES = ['chat_template.jinja', 'processor_config.json', 'alignment_tokenizer/tokenizer.json',
                'alignment_tokenizer/tokenizer_config.json']
FILES = ['config.json', 'generation_config.json', 'special_tokens_map.json', 'tokenizer_config.json', 'tokenizer.json']
MODELS = {
    'cohere': ('CohereLabs/cohere-transcribe-2.0', 'e7a14c47621a0b2f905fe22e42f601ac0e218201',
               'fa297096a0ca09110b7d21c89a8987ed5e8bfbd377809221dd45f0da11319e30', COHERE_FILES),
    'nano': ('CohereLabs/cohere-transcribe-2.0-nano', 'd99838e261282b5198596c33d7a106ca66230ff0',
             '4b59b6cec716eb988ac7e2e519293d42c5ddd6c615f58914849508f6d2bedc14', COHERE_FILES),
    'whisper': ('openai/whisper-large-v3-turbo', '41f01f3fe87f28c78e2fbf8b568835947dd65ed9',
                '542566a422ae4f3fd23f1ba11add198fca01bbf82e66e6a2857b3f608b1eb9d1',
                ['added_tokens.json', 'merges.txt', 'normalizer.json', 'preprocessor_config.json', 'vocab.json']),
}


def fetch(name, metadata_only=False):
    repo, rev, sha, extra = MODELS[name]
    base = Path('models') / name
    for file in FILES + extra + ([] if metadata_only else ['model.safetensors']):
        dest = base / file
        dest.parent.mkdir(parents=True, exist_ok=True)
        tmp = dest.with_suffix(dest.suffix + '.part')
        if not dest.exists():
            print(f'Fetching {name} {file}', flush=True)
            subprocess.run(['curl', '--fail', '--location', '--silent', '--show-error', '--retry', '4',
                            '--speed-limit', '1024', '--speed-time', '60', '--continue-at', '-', '-o', str(tmp),
                            f'https://huggingface.co/{repo}/resolve/{rev}/{file}'], check=True)
        if file == 'model.safetensors':
            with (dest if dest.exists() else tmp).open('rb') as stream:
                if hashlib.file_digest(stream, 'sha256').hexdigest() != sha:
                    raise ValueError(f'{name} weights failed SHA-256 verification')
            print(f'{repo} SHA-256 verified', flush=True)
        if not dest.exists():
            tmp.replace(dest)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--metadata-only', action='store_true')
    parser.add_argument('names', nargs='+', choices=MODELS)
    args = parser.parse_args()
    for name in args.names:
        fetch(name, args.metadata_only)
