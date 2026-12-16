"""Verify only the virtual cable with a synthetic tone. No keys or physical microphone."""
import numpy as np
from pathlib import Path
import sounddevice as sd
import subprocess
import time
wasapi = next(i for i, a in enumerate(sd.query_hostapis()) if "WASAPI" in a["name"])
device = next(i for i, d in enumerate(sd.query_devices()) if d["hostapi"] == wasapi
              and d["name"].startswith("CABLE Output (VB-Audio"))
chunks, flags = [], []
def capture(data, frames, timing, status):
    chunks.append(data[:, 0].copy())
    if status.input_overflow:
        flags.append(status)
with sd.InputStream(device=device, samplerate=48000, channels=2, dtype="float32", callback=capture):
    time.sleep(.22)
    subprocess.run([str(Path(__file__).resolve().parents[1] / "build" / "Tone.exe")],
                   timeout=5, check=True)
    time.sleep(.4)
x = np.concatenate(chunks)
overflow = bool(flags)
peak = np.argmax(abs(np.fft.rfft(x))) * 48000 / len(x)
active = sum(np.max(np.abs(t)) > .02 for t in x[:len(x)//960*960].reshape((-1, 960))) * .02
print("VB-CABLE loopback", peak, "Hz,", round(active, 3), "s, overflow", overflow)
assert not overflow and abs(peak - 730) < 2 and .70 < active < .90
