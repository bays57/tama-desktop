"""Silero + Kotoba-Whisper test. Takes only base64 synthesized WAVs on stdin."""
import base64
import io
import os
import pathlib
import queue
import statistics
import sys
import time
import wave
import numpy as np

sys.path.insert(0, str(pathlib.Path(os.environ["LOCALAPPDATA"])/"NagiDesk/VoiceEngine"))
sys.stdout.reconfigure(encoding="utf-8")
import worker

assert "sounddevice" not in sys.modules
decoder = worker.Decoder()
print("GPU" if decoder.cuda else "CPU")
timings = []
turns = 0
for line in sys.stdin:
    with wave.open(io.BytesIO(base64.b64decode(line))) as stream:
        assert (stream.getnchannels(), stream.getsampwidth()) == (1, 2)
        pcm = np.frombuffer(stream.readframes(stream.getnframes()), dtype=np.int16).astype(np.float32)/32768
        if stream.getframerate() != 16000:
            pcm = worker.soxr.resample(pcm, stream.getframerate(), 16000, quality="LQ")
    pcm = np.pad(pcm, (4096, 16384))
    jobs = queue.Queue()
    cap = worker.Capture(1, jobs, decoder.cuda)
    events = []
    cap.send = lambda kind, **data: events.append((kind, data))
    for frame in pcm[:len(pcm)//512*512].reshape(-1, 512):
        cap.detector.process(frame)
        while not jobs.empty():
            task = jobs.get()
            start = time.perf_counter()
            worker.decode_one(decoder, task)
            if task[-1] == ("prefetch" if decoder.cuda else "final"):
                timings.append((time.perf_counter()-start)*1000)
    cap.close()
    texts = [e["text"] for kind, e in events if kind == "text"]
    print("Kotoba ->", texts)
    assert len(texts) == 1, "Unexpected early or absent endpoint"
    turns += 1
assert turns == 6
print("median decode (ms)", round(statistics.median(timings), 1))
assert "sounddevice" not in sys.modules
