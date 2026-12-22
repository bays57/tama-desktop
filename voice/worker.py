"""Private 16 kHz Japanese speech worker. UTF-8 JSON lines over stdin/stdout."""
import collections
import ctypes
import json
import os
import pathlib
import queue
import re
import sys
import threading
import time

ROOT = pathlib.Path(__file__).resolve().parent
os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
os.environ["OMP_NUM_THREADS"] = "4"
dll_dirs = []
if os.name == "nt":
    for directory in (pathlib.Path(sys.prefix) / "Lib/site-packages/nvidia").glob("*/bin"):
        dll_dirs.append(os.add_dll_directory(str(directory)))
        os.environ["PATH"] = str(directory) + os.pathsep + os.environ.get("PATH", "")

import numpy as np
import soxr
import ctranslate2
from faster_whisper import WhisperModel
from faster_whisper.vad import get_vad_model

RATE = 16000
BLOCK = 512  # 32 ms, required by Silero v6
output_lock = threading.Lock()


def emit(kind, **data):
    with output_lock:
        try:
            print(json.dumps(dict(type=kind, **data), ensure_ascii=False), flush=True)
        except (OSError, ValueError):
            os._exit(0)


def can_cuda():
    try:
        if not ctranslate2.get_cuda_device_count():
            return False
        for dll in ("cudart64_12.dll", "cublas64_12.dll", "cudnn64_9.dll"):
            ctypes.WinDLL(dll)
        return True
    except Exception:
        return False


class Decoder:
    def __init__(self):
        self.cuda = can_cuda()
        try:
            self.model = self.load_model(self.cuda)
            # Pay CUDA initialization cost before the first live utterance.
            self.decode(np.zeros(12800, dtype=np.float32))
        except Exception:
            if not self.cuda:
                raise
            self.model = None
            self.cuda = False
            self.model = self.load_model(False)

    @staticmethod
    def load_model(cuda):
        return WhisperModel(str(ROOT/"kotoba"), device="cuda" if cuda else "cpu",
                            compute_type="float16" if cuda else "int8", cpu_threads=6,
                            local_files_only=True)

    def decode(self, pcm, partial=False):
        segs, _ = self.model.transcribe(
            pcm, language="ja", task="transcribe", word_timestamps=False,
            without_timestamps=True, condition_on_previous_text=False, chunk_length=15,
            beam_size=1 if partial or not self.cuda else 3, temperature=0,
            repetition_penalty=1.05, vad_filter=False, hotwords="たま",
        )
        text = "".join(s.text.strip() for s in segs
                       if s.avg_logprob > -1.2 and (s.no_speech_prob < .8 or s.avg_logprob > -.5))
        if not text or re.fullmatch(r"(?:ご視聴ありがとうございました|[。！？、…\s])+[。！]*", text):
            return ""
        if re.search(r"(.{2,20})\1{5}", text):
            return ""
        # Keep ordinary words such as たまに and 玉を転がす intact.
        text = re.sub(r"^(?:たま|玉|多摩|タマ|(?i:tama))ー?[、,。\s]*(?=ちょっと|止まって|ストップ|待って|おやすみ|こんにちは|おはよう)", "たま、", text)
        return re.sub(r"^(?:たま|タマ|(?i:tama))ー?(?=[、,。!！?？\s]|$)", "たま", text)


class Gate:
    """Single-stream recurrent state for the bundled Silero v6 ONNX graph."""
    def __init__(self):
        self.net = get_vad_model().session
        self.reset()

    def reset(self):
        self.h = np.zeros((1, 1, 128), dtype=np.float32)
        self.c = np.zeros_like(self.h)
        self.context = np.zeros(64, dtype=np.float32)

    def probability(self, frame):
        x = np.concatenate((self.context, frame))[None]
        self.context = frame[-64:].copy()
        out, self.h, self.c = self.net.run(None, {"input": x, "h": self.h, "c": self.c})
        return float(out.reshape(-1)[0])


class Detector:
    """Frame-by-frame endpointing, independent of model decoding."""
    def __init__(self, send, submit, partials, gateway=None):
        self.send, self.submit, self.partials = send, submit, partials
        self.gate = gateway or Gate()
        self.pre = collections.deque(maxlen=12)
        self.utterance = 0
        self.preview = None
        self.blocked = False
        self.reset()

    def reset(self):
        self.pre.clear()
        self.active = []
        self.seed = self.voiced = self.quiet = 0
        self.next_partial = 30
        self.preview = None
        self.gate.reset()

    def process(self, frame, playback=False, block=False):
        if block:
            if not self.blocked:
                self.reset()
            self.blocked = True
            return
        self.blocked = False
        power = float(np.sqrt(np.mean(frame ** 2)))
        prob = self.gate.probability(frame)
        if not self.active:
            self.pre.append(frame.copy())
            if prob >= (.86 if playback else .58) and power >= (.004 if playback else .0009):
                self.seed += 1
            else:
                self.seed = max(0, self.seed - 2)
            if self.seed >= (7 if playback else 3):
                self.utterance += 1
                self.voiced = self.seed
                self.active = list(self.pre)
                self.pre.clear()
                self.send("speech", turn=self.utterance)
            return
        self.active.append(frame.copy())
        if prob > .34 and power > .0005:
            self.voiced += 1
            self.quiet = 0
        else:
            self.quiet += 1
        frames = len(self.active)
        # Decode while the speaker pauses. A sentence ending with e.g. を, に or
        # けど needs a little more continuation time than a complete question.
        signature = (self.utterance, frames - self.quiet)
        candidate = self.preview
        draft = candidate[1] if candidate and candidate[0] == signature else ""
        wait = (13 if draft else 17) if self.partials else 21
        if draft and re.search(r"(?:を|に|が|で|と|は|から|けど|けれど|ので|あと|その|あの|えっと|タマ|たま|こんばんは|こんにちは)[、,。…\s]*$", draft):
            wait = 23
        # A short name can be a complete draft before the speaker continues.
        # Keep standalone nouns as spoken and extend only this vocative pause.
        if draft and re.fullmatch(r"(?:ねえ[、, ]*)?(?:タマ|玉|多摩|たま|(?i:tama))ー?(?:ちゃん|くん|さん)?[、,。…!！\s]*", draft):
            wait = 26
        if self.quiet >= wait or frames >= 455:
            if self.voiced >= 5:
                self.submit(np.concatenate(self.active), signature, "final")
            else:
                self.send("empty", turn=self.utterance)
            self.reset()
        elif self.partials and self.quiet == 6 and self.voiced >= 5:
            self.submit(np.concatenate(self.active), signature, "prefetch")
        elif self.partials and self.quiet < 4 and frames >= self.next_partial:
            self.next_partial = frames + (18 if frames < 100 else 28)
            self.submit(np.concatenate(self.active), signature, "partial")


class Capture:
    def __init__(self, key, jobs, partials):
        self.key, self.jobs = key, jobs
        self.stop_event = threading.Event()
        self.chunk_queue = queue.Queue(maxsize=100)
        self.stream = None
        self.processor = None
        self.playback = self.block = False
        self.mute_until = 0.
        self.latest_final = 0
        self.cache = None
        self.detector = Detector(self.send, self.submit, partials)

    def send(self, kind, **metadata):
        if not self.stop_event.is_set():
            emit(kind, id=self.key, **metadata)

    def submit(self, pcm, signature, stage):
        turn = signature[0]
        if stage != "final" and not self.jobs.empty():
            return
        if stage == "final":
            self.latest_final = turn
        try:
            self.jobs.put_nowait((self, pcm, signature, stage))
        except queue.Full:
            if stage == "final":
                self.fail("音声の処理が追いつきません。少し待ってから再開してください。")

    def set_playback(self, active, block):
        if self.block and not active:
            self.mute_until = time.monotonic() + .18
        self.block = active and block
        self.playback = active

    def open(self):
        # PortAudio is only initialized after explicit permission from the UI.
        import sounddevice as sd
        candidates = [h['default_input_device'] for h in sd.query_hostapis()
                      if h['name'] == "Windows WASAPI" and h['default_input_device'] >= 0]
        candidates.append(sd.default.device[0])
        for device in dict.fromkeys(candidates):
            stream = None
            try:
                if device < 0:
                    continue
                info = sd.query_devices(device, "input")
                rate = int(info["default_samplerate"])
                stream = sd.InputStream(device=device, channels=1, samplerate=rate,
                                        blocksize=0, latency="low", dtype="float32",
                                        callback=self.callback)
                stream.start()
                self.stream = stream
                self.send("listening", microphone=info.get("name", ""))
                self.processor = threading.Thread(target=self.process, args=(rate,), daemon=True)
                self.processor.start()
                return
            except Exception:
                if stream is not None:
                    stream.close(ignore_errors=True)
        self.fail("マイクを開けません。Windows の既定の入力デバイスとマイクのアクセス許可を確認してください。")

    def callback(self, data, frames, times, status):
        if not self.stop_event.is_set():
            try:
                self.chunk_queue.put_nowait(data[:, 0].copy())
            except queue.Full:
                pass

    def process(self, rate):
        try:
            resampler = soxr.ResampleStream(rate, RATE, 1, dtype="float32", quality="LQ") if rate != RATE else None
            pcm = np.zeros(0, dtype=np.float32)
            last_meter = 0
            while not self.stop_event.is_set():
                try:
                    data = self.chunk_queue.get(timeout=1.5)
                except queue.Empty:
                    if not self.stop_event.is_set():
                        self.fail("マイクの入力が途切れました。デバイスの接続を確認してください。")
                    return
                if data is None or self.stop_event.is_set():
                    return
                if resampler is not None:
                    data = resampler.resample_chunk(data)
                pcm = np.concatenate((pcm, data))
                while pcm.size >= BLOCK and not self.stop_event.is_set():
                    frame, pcm = pcm[:BLOCK], pcm[BLOCK:]
                    now = time.monotonic()
                    if now - last_meter >= .14:
                        self.send("level", value=round(min(1., float(np.sqrt(np.mean(frame ** 2))) * 9.), 3))
                        last_meter = now
                    self.detector.process(frame, self.playback, self.block or now < self.mute_until)
        except Exception:
            self.fail("音声の検出に失敗しました。マイクを確認して再開してください。")

    def fail(self, message):
        if not self.stop_event.is_set():
            self.close()
            emit("error", id=self.key, message=message)

    def close(self):
        self.stop_event.set()
        self.cache = None
        stream, self.stream = self.stream, None
        if stream is not None:
            stream.abort(ignore_errors=True)
            stream.close(ignore_errors=True)
        try:
            self.chunk_queue.put_nowait(None)
        except queue.Full:
            pass
        runner = self.processor
        if runner is not None and runner is not threading.current_thread() and runner.is_alive():
            runner.join(timeout=.2)


def decode_jobs(model, jobs):
    while True:
        task = jobs.get()
        if task is None:
            return
        decode_one(model, task)
        del task


def decode_one(model, task):
    capture, pcm, signature, stage = task
    turn = signature[0]
    if capture.stop_event.is_set() or (stage != "final" and capture.latest_final >= turn):
        return
    try:
        cache = capture.cache
        cached = cache is not None and cache[0] == signature
        text = cache[1] if cached else model.decode(pcm, stage == "partial")
        if stage == "final":
            capture.cache = None
            capture.send("text" if text else "empty", turn=turn, text=text)
        else:
            if stage == "prefetch" and not capture.stop_event.is_set():
                capture.cache = (signature, text)
                capture.detector.preview = (signature, text)
            if text and capture.latest_final < turn:
                capture.send("partial", turn=turn, text=text)
    except Exception:
        capture.fail("日本語の音声認識に失敗しました。ほかのアプリの GPU 使用量を確認してください。")


def main():
    sys.stdin.reconfigure(encoding="utf-8-sig")
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        model = Decoder()
        Gate().probability(np.zeros(BLOCK, dtype=np.float32))
    except Exception:
        emit("error", message="日本語音声モデルを開けません。音声エンジンを再セットアップしてください。")
        return 1
    jobs = queue.Queue(maxsize=5)
    decoder = threading.Thread(target=decode_jobs, args=(model, jobs), daemon=True)
    decoder.start()
    emit("ready", device="Kotoba-Whisper · " + ("GPU" if model.cuda else "CPU"))
    capture = None
    try:
        for line in sys.stdin:
            try:
                data = json.loads(line)
                cmd = data.get("cmd")
            except (ValueError, AttributeError):
                continue
            if cmd == "quit":
                break
            if cmd == "playback" and capture is not None:
                if data.get("id", capture.key) == capture.key:
                    capture.set_playback(data.get("active") is True, data.get("block") is True)
            elif cmd == "stop" and capture is not None and data.get("id", capture.key) == capture.key:
                capture.close()
                capture = None
            elif cmd == "start" and type(data.get("id")) is int:
                if capture is not None:
                    capture.close()
                try:
                    capture = Capture(data["id"], jobs, model.cuda)
                    capture.open()
                except Exception:
                    if capture is not None:
                        capture.close()
                    capture = None
                    emit("error", id=data["id"], message="マイクの初期化に失敗しました。")
    finally:
        if capture is not None:
            capture.close()
        try:
            jobs.put_nowait(None)
        except queue.Full:
            pass
        decoder.join(timeout=.5)
    return 0


if __name__ == "__main__":
    sys.exit(main())
