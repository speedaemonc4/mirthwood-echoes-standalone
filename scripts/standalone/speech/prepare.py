"""Prepare the private Windows speech payload. Requires Python 3.11+, no system C compiler."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tarfile
import urllib.request
import zipfile

SHERPA = "https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx"
WHEELS = "https://files.pythonhosted.org/packages"
MODEL = "sherpa-onnx-pocket-tts-int8-2026-01-26"
SOURCES = {
    "managed.zip": (
        f"{SHERPA}/1.13.8/org.k2fsa.sherpa.onnx.1.13.8.nupkg",
        "f89f28fc6fbbc894a46c2c73b040780ec6ea7a21400d9d219dce4d2333981d57"),
    "windows.zip": (
        f"{SHERPA}.runtime.win-x64/1.13.8/org.k2fsa.sherpa.onnx.runtime.win-x64.1.13.8.nupkg",
        "2257c06893d1d90792ea3157606de33a51122d935b6913bed5442d2ffb9e9bd7"),
    "pocket.tar.bz2": (
        f"https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/{MODEL}.tar.bz2",
        "f4da7c7bd465f7b91e89191487fe90504396a51d6f0bcf94d0787633e2657293"),
    "ps.zip": (
        "https://codeload.github.com/cmusphinx/pocketsphinx/zip/refs/tags/v5.1.1",
        "4f34f87e547ba402e88148dce5d187c2d105c9f2c0d2c48995541d2dc91fe966"),
    "zig.zip": (
        f"{WHEELS}/9d/53/b15661c6f4442c0e1ec1223c17f7a47e5cc108cb171bbdadbc675479582d/ziglang-0.14.1-py3-none-win_amd64.whl",
        "e4f7e089a44d5ce34181853a90cdb8456e63c6640f5d44b844a117055326c375"),
    "SHERPA-LICENSE.txt": (
        "https://raw.githubusercontent.com/k2-fsa/sherpa-onnx/v1.13.8/LICENSE",
        "cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30"),
    "ONNX-LICENSE.txt": (
        "https://raw.githubusercontent.com/microsoft/onnxruntime/v1.28.2/LICENSE",
        "2f07c72751aed99790b8a4869cf2311df85a860b22ded05fa22803587a48922c"),
    "ONNX-NOTICES.txt": (
        "https://raw.githubusercontent.com/microsoft/onnxruntime/v1.28.2/ThirdPartyNotices.txt",
        "0e07b95f3a8d6230037707c5c4a2b554d12c4cb67369669ac255635528ffcee2"),
}


def digest(path):
    with path.open("rb") as src:
        return hashlib.file_digest(src, "sha256").hexdigest()


def fetch(cache, name):
    url, expected = SOURCES[name]
    path = cache / name
    if path.is_file() and digest(path) == expected:
        return
    temporary = path.with_suffix(".part")
    with urllib.request.urlopen(url, timeout=90) as src, temporary.open("wb") as dst:
        shutil.copyfileobj(src, dst)
    if digest(temporary) != expected:
        raise ValueError(f"Unexpected SHA-256 for {name} from {url}")
    temporary.replace(path)


def build_alignment(cache, output):
    # Build the native alignment library with Windows' LLP64 ABI. The en-US acoustic
    # model and dictionary come from the existing Echoes alignment archive.
    source = cache / "pocketsphinx-5.1.1"
    build = cache / "build"
    (build / "pocketsphinx").mkdir(parents=True, exist_ok=True)
    for archive in ("ps.zip", "zig.zip"):
        with zipfile.ZipFile(cache / archive) as package:
            package.extractall(cache)
    header = """#define DEFAULT_RADIX 12
#define HAVE_LONG_LONG 1
#define HAVE_POPEN 1
#define HAVE_SNPRINTF 1
#define HAVE_SYS_STAT_H 1
#define HAVE_SYS_TYPES_H 1
#define HAVE_STDINT_H 1
#define HAVE_UNISTD_H 1
#define SIZEOF_LONG 4
#define SIZEOF_LONG_LONG 8
#define PACKAGE_NAME "PocketSphinx"
#define PACKAGE_VERSION "5.1.1"
#define PACKAGE_STRING "PocketSphinx 5.1.1"
"""
    (build / "config.h").write_text(header, encoding="ascii")
    (build / "pocketsphinx/sphinx_config.h").write_text(header, encoding="ascii")
    files = re.findall(r"^[\w/.]+\.c$", (source / "src/CMakeLists.txt").read_text(), re.M)
    environment = dict(os.environ, ZIG_GLOBAL_CACHE_DIR=str(cache / "zig-cache"),
                       ZIG_LOCAL_CACHE_DIR=str(cache / "zig-cache-local"), TEMP=str(build), TMP=str(build))
    subprocess.run([
        cache / "ziglang/zig.exe", "cc", "-target", "x86_64-windows-gnu", "-shared", "-O2",
        "-DNDEBUG", "-DHAVE_CONFIG_H", "-DSPHINX_DLL", "-DPOCKETSPHINX_EXPORTS",
        "-DSPHINXBASE_EXPORTS", "-DPS_USE_THREAD_LOCAL_RNG", f"-I{build}", "-I.", "-I../include",
        *files, "-o", build / "pocketsphinx.dll",
    ], cwd=source / "src", env=environment, check=True, timeout=480)
    shutil.copyfile(build / "pocketsphinx.dll", output / "pocketsphinx.dll")
    shutil.copyfile(source / "LICENSE", output / "speech/POCKETSPHINX-LICENSE.txt")


def prepare(cache, output):
    cache.mkdir(parents=True, exist_ok=True)
    models = output / "speech"
    models.mkdir(parents=True, exist_ok=True)
    for name in SOURCES:
        fetch(cache, name)
        if name.endswith(".txt"):
            shutil.copyfile(cache / name, models / name)
    with zipfile.ZipFile(cache / "managed.zip") as managed:
        (output / "sherpa-onnx.dll").write_bytes(managed.read("lib/net10.0/sherpa-onnx.dll"))
    with zipfile.ZipFile(cache / "windows.zip") as native:
        for name in ("onnxruntime.dll", "sherpa-onnx-c-api.dll"):
            (output / name).write_bytes(native.read("runtimes/win-x64/native/" + name))
    weights = {}
    with tarfile.open(cache / "pocket.tar.bz2") as archive:
        for name in ("lm_flow.int8.onnx", "lm_main.int8.onnx", "encoder.onnx", "decoder.int8.onnx",
                     "text_conditioner.onnx", "vocab.json", "token_scores.json", "LICENSE", "README.md"):
            with archive.extractfile(f"{MODEL}/{name}") as src, (models / name).open("wb") as dst:
                shutil.copyfileobj(src, dst)
            if name.endswith((".onnx", ".json")):
                weights[name] = digest(models / name)
    (models / "weights.json").write_text(json.dumps(weights, indent=2), encoding="ascii")
    build_alignment(cache, output)
    (models / "NOTICE.txt").write_text(
        "Pocket TTS by Kyutai (https://huggingface.co/kyutai/pocket-tts), CC BY 4.0, see LICENSE.\n"
        "ONNX export by KevinAHM, quantized model distributed by the sherpa-onnx project.\n"
        "Echoes uses the exported weights unchanged with its own voice recordings.\n"
        f"{SOURCES['pocket.tar.bz2'][0]}\n"
        "sherpa-onnx 1.13.8 (https://github.com/k2-fsa/sherpa-onnx), Apache 2.0.\n"
        "ONNX Runtime 1.28.2 by Microsoft (https://github.com/microsoft/onnxruntime), MIT.\n"
        "PocketSphinx 5.1.1 (https://github.com/cmusphinx/pocketsphinx), see POCKETSPHINX-LICENSE.txt.\n",
        encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    prepare(args.cache.resolve(), args.output.resolve())
