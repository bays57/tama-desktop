"""Offline checks in the Kotoba-Whisper environment. No GPU, model weights or devices needed."""
import sys
import base64
import io
import json
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'voice'))
import cotton
import numpy as np


class Prosody(unittest.TestCase):
    def test_reo_reference(self):
        class FakeModel:
            def create_voice_clone_prompt(self, ref_audio, ref_text):
                return ref_audio, ref_text

        signal = np.tile(np.array([-16384, 16384], dtype="<i2"), 12000)
        packet = json.dumps(dict(text="俺はれお。", pcm=base64.b64encode(signal).decode())).encode()
        source = io.BytesIO(packet + b"\nnext")
        (audio, rate), line = cotton.reference_prompt(FakeModel(), np, source)
        self.assertEqual((line, rate, source.read()), ("俺はれお。", 24000, b"next"))
        np.testing.assert_array_equal(audio[:rate], signal / 32768.)
        np.testing.assert_array_equal(audio[rate:], np.zeros(rate // 2))

    def test_phrases(self):
        self.assertEqual(list(cotton.segments("この ステージ, どう 思う ?!　僕なら、隠すよ。")),
                         ["このステージ、どう思う？", "僕なら、隠すよ。"])
        self.assertEqual(list(cotton.segments("「逃げる？」って聞いた。HP は 12,000 だよ！")),
                         ["「逃げる？」って聞いた。", "HP は 12,000 だよ！"])
        self.assertEqual(list(cotton.segments("ねえ、 、、今日は何を作ろっか…？。")), ["ねえ、今日は何を作ろっか…？"])
        self.assertEqual(list(cotton.segments("A test!!\n[宝箱](https://invalid/abc)だよ。")), ["A test！", "宝箱だよ。"])
        self.assertEqual(list(cotton.segments("https://invalid/abc\n" + chr(96)*3+"code")), [])
        self.assertEqual(len(list(cotton.segments("あ"*200))), 4)

    def test_pause_across_chunks(self):
        silence = np.zeros(240, dtype=np.float32)
        # A short consonant is kept even if its average power is very low.
        sound = silence.copy()
        sound[39] = .006
        chunks = np.concatenate([silence]*13+[sound]+[silence]*70+[sound]+[silence]*14)
        expected = np.concatenate([silence]*4+[sound]+[silence]*26+[sound]+[silence]*14)
        for step in (240, 7680, 11520, len(chunks)):
            limiter = cotton.PauseLimiter()
            actual = np.concatenate([limiter.apply(chunks[i:i+step], np) for i in range(0, len(chunks), step)])
            np.testing.assert_array_equal(actual, expected)
        voice = np.sin(np.arange(14622)*.086).astype(np.float32)
        np.testing.assert_array_equal(cotton.PauseLimiter().apply(voice, np), voice)


if __name__ == '__main__':
    unittest.main()
