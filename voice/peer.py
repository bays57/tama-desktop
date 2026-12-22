"""WebRTC media only. No keys, files, device access, web server or STUN service.
Private stdio frames: O/A offer/answer, M PCM16 mono 24 kHz, C ready, Q hangup.
"""
import asyncio
import base64
from fractions import Fraction
import json
import os
import sys
import threading

import av
from aiortc import (RTCBundlePolicy, RTCConfiguration, RTCPeerConnection,
                    RTCSessionDescription, MediaStreamTrack, RTCRtpSender)
from aiortc.mediastreams import MediaStreamError

RATE, SAMPLES = 24000, 480
BLOCK = SAMPLES * 2


def send(code, data=b""):
    try:
        sys.stdout.buffer.write(code.encode("ascii") + base64.b64encode(data) + b"\n")
        sys.stdout.buffer.flush()
    except OSError:
        os._exit(0)


class Outgoing(MediaStreamTrack):
    kind = "audio"

    def __init__(self):
        super().__init__()
        self.buffer = bytearray()
        self.samples = 0
        self.due = None

    def append(self, pcm):
        if len(pcm) % 2 or len(pcm) > 5*BLOCK:
            raise ValueError()
        self.buffer.extend(pcm)
        if len(self.buffer) > 10*BLOCK:
            del self.buffer[:-4*BLOCK]

    async def recv(self):
        loop = asyncio.get_running_loop()
        if self.due is None or loop.time()-self.due > .08:
            self.due = loop.time()
        await asyncio.sleep(max(0, self.due-loop.time()))
        self.due += SAMPLES/RATE
        data = bytes(self.buffer[:BLOCK])
        del self.buffer[:BLOCK]
        frame = av.AudioFrame(format="s16", layout="mono", samples=SAMPLES)
        frame.planes[0].update(data.ljust(BLOCK, b"\0"))
        frame.pts, frame.time_base, frame.sample_rate = self.samples, Fraction(1, RATE), RATE
        self.samples += SAMPLES
        return frame


async def run():
    loop = asyncio.get_running_loop()
    end = asyncio.Event()
    # Negotiate BUNDLE after parsing the audio m-line. With MAX_BUNDLE a
    # candidate-less data m-line can replace the audio candidates in aiortc.
    pc = RTCPeerConnection(RTCConfiguration(iceServers=[], bundlePolicy=RTCBundlePolicy.BALANCED))
    src = Outgoing()
    sender = pc.addTrack(src)
    trans = next(x for x in pc.getTransceivers() if x.sender == sender)
    trans.setCodecPreferences([c for c in RTCRtpSender.getCapabilities("audio").codecs
                               if c.mimeType.lower() == "audio/opus"])
    channel = pc.createDataChannel("oai-events")
    tasks = set()
    result = loop.create_future()

    def receive(line):
        try:
            cmd = line[:1]
            if cmd == b"A" and not result.done():
                result.set_result(base64.b64decode(line[1:], validate=True).decode("utf-8"))
            elif cmd == b"M":
                src.append(base64.b64decode(line[1:], validate=True))
            else:
                end.set()
        except Exception:
            send("E", b"input")
            end.set()

    def read():
        try:
            while True:
                line = sys.stdin.buffer.readline(262144).strip()
                if not line or line == b"Q":
                    break
                loop.call_soon_threadsafe(receive, line)
        finally:
            if not loop.is_closed():
                loop.call_soon_threadsafe(end.set)

    async def play(track):
        resampler = av.AudioResampler(format="s16", layout="mono", rate=RATE, frame_size=SAMPLES)
        try:
            while not end.is_set():
                frame = await track.recv()
                for packet in resampler.resample(frame):
                    send("M", bytes(packet.planes[0])[:packet.samples*2])
        except (MediaStreamError, asyncio.CancelledError):
            pass
        except Exception:
            send("E", b"audio")
        finally:
            end.set()

    @pc.on("track")
    def on_track(track):
        if track.kind == "audio":
            tasks.add(asyncio.create_task(play(track)))

    @pc.on("connectionstatechange")
    def connection():
        send("P",pc.connectionState.encode("ascii"))
        if pc.connectionState == "connected":
            send("C")
        if pc.connectionState in ("failed", "closed"):
            if not end.is_set():
                send("E", b"connection")
            end.set()

    @pc.on("iceconnectionstatechange")
    def ice():
        send("P",("ice-"+pc.iceConnectionState).encode("ascii"))

    @channel.on("message")
    def data(message):
        # Only captions are needed here. Never relay tools, raw control messages
        # or credentials to the desktop UI.
        if not isinstance(message, str) or len(message)>65536:
            return
        try:
            event = json.loads(message)
            k = {"session.input_transcript.delta": "I", "session.output_transcript.delta": "O"}.get(event["type"])
            if k and isinstance(event.get("delta"), str):
                send("U" if k=="I" else "V", event["delta"][:4096].encode("utf-8"))
        except (KeyError, ValueError, TypeError):
            return

    threading.Thread(target=read, daemon=True).start()
    try:
        offer = await pc.createOffer()
        await pc.setLocalDescription(offer)
        # The server is ICE-lite. Use the original offer (before gathering)
        # to avoid passing local interface addresses in signalling.
        send("O", offer.sdp.encode("utf-8"))
        stopper = asyncio.create_task(end.wait())
        tasks.add(stopper)
        await asyncio.wait([stopper, result], timeout=30, return_when=asyncio.FIRST_COMPLETED)
        if end.is_set():
            return
        if not result.done():
            send("E", b"timeout")
            return
        await pc.setRemoteDescription(RTCSessionDescription(type="answer", sdp=result.result()))
        await end.wait()
    finally:
        end.set()
        for task in tasks:
            task.cancel()
        src.stop()
        await pc.close()


if __name__ == "__main__":
    try:
        if sys.platform=="win32":
            asyncio.set_event_loop_policy(asyncio.WindowsSelectorEventLoopPolicy())
        asyncio.run(run())
    except Exception:
        send("E", b"peer")
    finally:
        os._exit(0)
