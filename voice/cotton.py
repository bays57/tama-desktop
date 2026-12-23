"""One local synthetic voice per worker. UTF-8 JSON via stdio."""
import base64
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import threading
import time

ROOT = Path(__file__).resolve().parent
sys.path[:0] = [str(ROOT / "fast"), str(ROOT / "libs")]
for key in ("OPENAI_API_KEY", "ANTHROPIC_API_KEY", "CODEX_API_KEY", "HF_TOKEN"):
    os.environ.pop(key, None)
for key in ("OMP_NUM_THREADS", "MKL_NUM_THREADS", "OPENBLAS_NUM_THREADS"):
    os.environ[key] = "2"
os.environ.update(HF_HUB_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1", TOKENIZERS_PARALLELISM="false",
                  HF_HOME=str(ROOT / "hf"))
REFERENCE = "おかえり。ねえ、僕、ちょっといいこと思いついたよ。"
RATE = 24000


# Only the local speech copy is edited. Leave subtitles, history, and the
# speaker reference alone. A pause in a caption is not always a word break.
JAPANESE = r"ぁ-ゖァ-ヺー一-鿿々〆"
SENTENCE_MARKS = str.maketrans("?!", "？！")


def spoken_text(text):
    text = re.sub(r"[ \t　]+", " ", text).strip()
    text = re.sub(rf"(?<=[{JAPANESE}]) (?=[{JAPANESE}])", "", text)
    text = text.translate(SENTENCE_MARKS)
    text = re.sub(r"(?<!\d)[,，]|[,，](?!\d)", "、", text)
    text = re.sub(r" *([、。！？]) *", r"\1", text)
    text = re.sub(r"[！？。]{2,}", lambda m: "？" if "？" in m[0] else "！" if "！" in m[0] else "。", text)
    text = re.sub(r"、+(?=[。！？])", "", text)
    return re.sub("、{2,}", "、", text)


def segments(text):
    # Deliberately omit headings, URLs, code, and markup from spoken replies.
    text = re.sub(r"(?s)\x60{3}.*?(?:\x60{3}|$)", " ", text)
    text = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", text)
    text = re.sub(r"https?://[^\s、。！？]+|[\x60*_#>|~]", " ", text)
    text = spoken_text(text)
    # Quoted questions such as 「行く？」って聞いてみる。 share one contour.
    for part in re.findall(r"(?:「[^「」\n]*」|『[^『』\n]*』|（[^（）\n]*）|[^。！？\n])+[。！？]*", text):
        while len(part) > 65:
            split = max(part.rfind(c, 18, 65) for c in "、 ")
            stop = split + 1 if split >= 0 else 60
            piece, part = part[:stop].strip(), part[stop:].strip()
            if re.search(r"[^\W_]", piece):
                yield piece
        if re.search(r"[^\W_]", part):
            yield part.strip()


def room(loading):
    import psutil
    try:
        row = subprocess.check_output(
            ["nvidia-smi", "-i", "0", "--query-gpu=memory.free,utilization.gpu",
             "--format=csv,noheader,nounits"], text=True, timeout=5,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        free, usage = map(int, row.strip().split(","))
        ram = psutil.virtual_memory().available / 2**30
        return free >= (6500 if loading else 2800) and usage < (70 if loading else 85) and ram > (4 if loading else 2)
    except (OSError, ValueError, subprocess.SubprocessError):
        return False


def has_room(loading):
    if room(loading):
        return True
    time.sleep(.45)
    return room(loading)


class PauseLimiter:
    """Bound dead air in 10 ms blocks. No lookahead or changes to voiced samples."""
    def __init__(self):
        self.silent = 0
        self.leading = True

    def apply(self, audio, np):
        size = RATE // 100
        end = len(audio) // size * size
        if not end:
            return audio
        frames = audio[:end].reshape(-1, size)
        # Require both low average energy and low peaks. Keep soft consonants,
        # breaths and intentional short pauses, including across chunk edges.
        quiet = (np.mean(frames*frames, axis=1) < 1e-6) & (np.max(np.abs(frames), axis=1) < .004)
        keep = np.ones(len(frames), dtype=bool)
        for i, silent in enumerate(quiet):
            if silent:
                self.silent += 1
                keep[i] = self.silent <= (4 if self.leading else 26)
            else:
                self.silent = 0
                self.leading = False
        if keep.all():
            return audio
        return np.concatenate((frames[keep].reshape(-1), audio[end:]))


def reference_prompt(model, np, source):
    """The executable sends Reo's bundled PCM once, before the command loop."""
    clip = json.loads(source.readline(800000))
    samples = np.frombuffer(base64.b64decode(clip["pcm"], validate=True), dtype="<i2")
    if not RATE <= len(samples) <= 12*RATE:
        raise ValueError("Invalid reference")
    audio = np.pad(samples.astype(np.float32) / 32768, (0, RATE//2))
    return model.create_voice_clone_prompt(ref_audio=(audio, RATE), ref_text=clip["text"])


class Synth:
    def __init__(self, reo=False):
        import torch
        import numpy as np
        from faster_qwen3_tts import FasterQwen3TTS
        self.torch, self.np = torch, np
        torch.set_num_threads(2)
        torch.set_num_interop_threads(1)
        # PyTorch allocation cap. Windows, the CUDA runtime and drivers allocate separately.
        torch.cuda.set_per_process_memory_fraction(.30, device=0)
        self.model = FasterQwen3TTS.from_pretrained(
            str(ROOT / "Base-0.6B"), device="cuda:0", dtype=torch.bfloat16,
            max_seq_len=640, attn_implementation="sdpa", local_files_only=True)
        if reo:
            prompt = reference_prompt(self.model.model, np, sys.stdin.buffer)
            self.voice = dict(voice_clone_prompt=prompt)
        else:
            self.voice = dict(ref_audio=str(ROOT / "K.wav"), ref_text=REFERENCE)
        # Capture graphs and cache one in-memory speaker prompt before user audio.
        for _ in self.speech("うん。", threading.Event(), warmup=True):
            pass

    def speech(self, text, cancel, warmup=False):
        torch, np = self.torch, self.np
        started = None
        count = 0
        with torch.inference_mode():
            for seq, phrase in enumerate(segments(text)):
                if cancel.is_set():
                    return
                if seq and not room(False):
                    raise BlockingIOError()
                torch.manual_seed(519 + seq)
                pauses = PauseLimiter()
                gain = 1.0
                chunks = self.model.generate_voice_clone_streaming(
                    text=phrase, language="Japanese", non_streaming_mode=True,
                    max_new_tokens=min(330, 55+6*len(phrase)),
                    chunk_size=4, temperature=.75, top_p=.93, **self.voice)
                for audio, sr, _ in chunks:
                    if cancel.is_set():
                        return
                    if sr != RATE or not np.isfinite(audio).all():
                        raise ValueError("Bad PCM")
                    audio = audio.reshape(-1)
                    if not len(audio):
                        continue
                    if warmup:
                        return
                    # Smooth gain changes across frames, with headroom for excited speech.
                    power = float(np.sqrt(np.mean(audio*audio)))
                    target = min(2., max(.60, .060/power)) if power > .018 else gain
                    new = gain*.6 + target*.4
                    pcm = audio * np.linspace(gain, new, len(audio), dtype=np.float32)
                    gain = new
                    pcm = pauses.apply(pcm, np)
                    if not len(pcm):
                        continue
                    count += len(pcm)
                    pcm = np.rint(np.clip(pcm, -.91, .91)*32767).astype("<i2").tobytes()
                    for at in range(0, len(pcm), 32000):
                        if cancel.is_set():
                            return
                        yield pcm[at:at+32000]
                    if started is None:
                        started = time.monotonic()
                    # Do not render a whole multi-paragraph answer while the player is
                    # still on the first phrase. Waiting is immediately interruptible.
                    delay = count/RATE - (time.monotonic()-started) - 1.35
                    if delay > 0 and cancel.wait(delay):
                        return
                    if delay > 0 and count % (RATE*3) < len(pcm)//2 and not has_room(False):
                        raise BlockingIOError()

def serve(direct=False, reo=False):
    import psutil
    if os.name == "nt":
        psutil.Process().nice(psutil.BELOW_NORMAL_PRIORITY_CLASS)
    protocol = sys.stdout.buffer
    sys.stdout = sys.stderr  # library progress must never share the JSON channel

    def send(kind, turn=0, **extra):
        data = json.dumps(dict(type=kind, id=turn, **extra)).encode("ascii") + b"\n"
        try:
            protocol.write(data)
            protocol.flush()
        except OSError:
            os._exit(0)

    lock = threading.Condition()
    # CodexRtc ends the call at 30 minutes and closes stdin on disposal.
    # A direct worker blocks on the condition between turns without polling
    # the GPU. Keep the shorter fallback for ordinary read-aloud sessions.
    idle_seconds = 1800 if direct else 75
    job = None
    active = None
    quitting = False

    def run():
        nonlocal job
        try:
            if not has_room(True):
                send("busy")
                return
            engine = Synth(reo)
            threading.Thread(target=commands, daemon=True).start()
            send("ready")
            while True:
                with lock:
                    if not lock.wait_for(lambda: job is not None or quitting, timeout=idle_seconds) or quitting:
                        return
                    turn, text, cancelled = job
                    job = None
                if cancelled.is_set():
                    continue
                if not has_room(False):
                    send("busy")
                    return
                for chunk in engine.speech(text, cancelled):
                    if cancelled.is_set():
                        break
                    send("pcm", turn, pcm=base64.b64encode(chunk).decode("ascii"))
                if not cancelled.is_set():
                    send("end", turn)
        except BlockingIOError:
            send("busy")
        except Exception:
            # Avoid writing exceptions containing dialogue or filesystem paths to the pipe.
            send("fault")
        finally:
            os._exit(0)

    def commands():
        nonlocal quitting, active, job
        try:
            for line in sys.stdin.buffer:
                message = json.loads(line)
                cmd = message["cmd"]
                turn = message.get("id")
                with lock:
                    if cmd == "say":
                        if active:
                            active[1].set()
                        active = (turn, threading.Event())
                        job = (turn, message["text"], active[1])
                        lock.notify()
                    elif cmd == "stop" and active and active[0] == turn:
                        active[1].set()
                    elif cmd == "quit":
                        break
        finally:
            with lock:
                quitting = True
                if active:
                    active[1].set()
                lock.notify()

    run()


if __name__ == "__main__":
    serve(direct="--direct" in sys.argv[1:], reo="--reo" in sys.argv[1:])
