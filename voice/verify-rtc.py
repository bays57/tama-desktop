"""Exercise the shipped peer and an in-process WebRTC audio sender. No account or devices."""
import asyncio
import base64
import math
import struct
from pathlib import Path
import os
import sys

from aiortc import RTCPeerConnection, RTCConfiguration, RTCSessionDescription

ROOT = Path(os.environ["LOCALAPPDATA"]) / "NagiDesk" / "CodexAudio"
sys.path.insert(0,str(ROOT))
import peer

async def check():
    class Tone(peer.Outgoing):
        async def recv(self):
            self.append(struct.pack("<480h",*(int(math.sin(i*math.pi/30)*6500) for i in range(480))))
            return await super().recv()

    process = await asyncio.create_subprocess_exec(
        sys.executable, "-I", "-u", str(ROOT/"peer.py"), stdin=asyncio.subprocess.PIPE,
        stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.DEVNULL)
    pc = RTCPeerConnection(RTCConfiguration(iceServers=[]))
    pc.addTrack(Tone())
    received=asyncio.Event()
    tasks=set()

    @pc.on("track")
    def listen(track):
        async def sample():
            while not received.is_set():
                frame=await track.recv()
                if max(memoryview(frame.planes[0]).cast("h")[:frame.samples])>300:
                    received.set()
        tasks.add(asyncio.create_task(sample()))

    try:
        packet=(await process.stdout.readline()).strip()
        assert packet.startswith(b"O")
        await pc.setRemoteDescription(RTCSessionDescription(
            type="offer",sdp=base64.b64decode(packet[1:]).decode("utf-8")))
        await pc.setLocalDescription(await pc.createAnswer())
        process.stdin.write(b"A"+base64.b64encode(pc.localDescription.sdp.encode("utf-8"))+b"\n")
        played=False
        while not played or not received.is_set():
            line=(await process.stdout.readline()).strip()
            assert line and not line.startswith(b"E")
            if line[:1]==b"M":
                pcm=base64.b64decode(line[1:])
                if max(memoryview(pcm).cast("h"))>300:
                    played=True
                process.stdin.write(line+b"\n")
        print("PASS: local WebRTC audio round trip, Opus and PCM. No microphone or speakers.")
    finally:
        for task in tasks:
            task.cancel()
        process.stdin.close()
        await pc.close()
        try:
            await asyncio.wait_for(process.wait(),3)
        except asyncio.TimeoutError:
            process.kill()
            await process.wait()

asyncio.run(asyncio.wait_for(check(),12))
