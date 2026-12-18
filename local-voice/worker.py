"""Offline reference-voice worker. JSON lines on stdin/stdout; no network server."""
import os
os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1", GRADIO_ANALYTICS_ENABLED="False")
import sys
import json
import time
import uuid
from pathlib import Path
from contextlib import redirect_stdout

ROOT = Path(__file__).resolve().parent
MODEL = ROOT / "models" / "Qwen3-TTS-12Hz-0.6B-Base"
CACHE = ROOT / "generated"
REFERENCE = ROOT / "reference.mp3"
PROTOCOL = sys.stdout
sys.stdout = sys.stderr


def emit(value):
    PROTOCOL.write("@@OMI@@" + json.dumps(value, ensure_ascii=True) + "\n")
    PROTOCOL.flush()


def load():
    import torch
    import soundfile as sf
    import numpy as np
    from qwen_tts import Qwen3TTSModel
    torch.set_num_threads(min(8, max(1, (os.cpu_count() or 4) // 2)))
    torch.set_num_interop_threads(2)
    model = Qwen3TTSModel.from_pretrained(str(MODEL), device_map="cpu", dtype=torch.float32, attn_implementation="sdpa", local_files_only=True)
    audio, sr = sf.read(str(REFERENCE), dtype="float32")
    if audio.ndim > 1:
        audio = audio.mean(axis=1)
    if len(audio) / sr < 2:
        raise ValueError("Reference audio must contain at least 2 seconds of clear speech.")
    if not np.isfinite(audio).all() or np.max(np.abs(audio)) < 0.001:
        raise ValueError("Reference audio is empty or invalid.")
    text_file = ROOT / "reference.txt"
    transcript = text_file.read_text(encoding="utf-8-sig").strip() if text_file.exists() else ""
    prompt = model.create_voice_clone_prompt(ref_audio=(audio, sr), ref_text=transcript or None, x_vector_only_mode=not bool(transcript))
    return model, prompt


def generate(model, prompt, text):
    import torch
    import soundfile as sf
    text = text.strip()
    if not text or len(text) > 300:
        raise ValueError("Local speech requires 1 to 300 characters per segment.")
    start = time.monotonic()
    with torch.inference_mode():
        waves, sr = model.generate_voice_clone(text=text, language="Auto", voice_clone_prompt=prompt, max_new_tokens=min(1536, max(192, len(text) * 16)), do_sample=False, subtalker_dosample=False)
    CACHE.mkdir(exist_ok=True)
    output = CACHE / (uuid.uuid4().hex + ".wav")
    sf.write(str(output), waves[0], sr, subtype="PCM_16")
    return {"ok": True, "path": str(output), "seconds": round(time.monotonic() - start, 2), "audio_seconds": round(len(waves[0]) / sr, 2)}


def main():
    try:
        model, prompt = load()
    except Exception as exc:
        emit({"ok": False, "error": type(exc).__name__ + ": " + str(exc)[:500]})
        return 1
    if len(sys.argv) > 1 and sys.argv[1] == "--preview":
        text = sys.argv[2] if len(sys.argv) > 2 else "Hello, I am Omi."
        try:
            result = generate(model, prompt, text)
            import shutil
            shutil.copyfile(result["path"], ROOT / "reference-voice-preview.wav")
            emit(result)
            return 0
        except Exception as exc:
            emit({"ok": False, "error": type(exc).__name__ + ": " + str(exc)[:500]})
            return 1
    emit({"ready": True})
    for line in sys.stdin:
        try:
            request = json.loads(line)
            if request.get("quit"):
                break
            emit(generate(model, prompt, request["text"]))
        except Exception as exc:
            emit({"ok": False, "error": type(exc).__name__ + ": " + str(exc)[:500]})
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
