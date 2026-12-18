"""Pre-render the exact built-in interaction lines with the local reference voice."""
import hashlib
import json
import re
import shutil
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
import worker

root = Path(__file__).resolve().parent
source = (root.parent / "DesktopPet.cs").read_text(encoding="utf-8-sig")
line = next(line for line in source.splitlines() if 'string[] words=action==' in line)
phrases = []
for text in re.findall(r'"([^"]*)"', line):
    if len(text) < 7 or re.fullmatch(r"[a-z]+", text):
        continue
    text = text.replace("♡", "").replace("✦", "").strip()
    if text not in phrases:
        phrases.append(text)
cache = root / "interaction-cache"
cache.mkdir(exist_ok=True)
model, prompt = worker.load()
for i, text in enumerate(phrases):
    target = cache / (hashlib.sha256(text.encode("utf-8")).hexdigest() + ".wav")
    if target.exists():
        continue
    result = worker.generate(model, prompt, text)
    shutil.move(result["path"], target)
    worker.emit({"completed": i+1, "total": len(phrases), "text": text, "seconds": result["seconds"]})
(cache / "manifest.json").write_text(json.dumps(phrases, ensure_ascii=False, indent=2), encoding="utf-8")
worker.emit({"complete": True, "count": len(phrases)})
