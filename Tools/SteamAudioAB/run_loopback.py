"""Run the dry and underwater DEMO-02 stereo captures on a separate local Windows client."""
import argparse
import json
from pathlib import Path
import subprocess
import time
import uuid


def start(exe, folder, role, medium, port):
    folder.mkdir(parents=True, exist_ok=False)
    args = [str(exe), "-noaudio", "-force-d3d11", "-screen-fullscreen", "0",
            "-screen-width", "640", "-screen-height", "360", "-job-worker-count", "3",
            "-raid-save", str(folder / "campaign.json"), "-raid-profile", str(uuid.uuid4()),
            "-raid-world-seed", "41401", "-raid-local-port", str(port), "-raid-" + role,
            "-raid-audio-film", str(folder), "-raid-audio-showcase", "-raid-spatial-trial",
            "-raid-spatial-pair", medium, "-raid-ui-probe", str(folder),
            "-logFile", str(folder / "player.log")]
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = 0
    return subprocess.Popen(args, cwd=exe.parent, startupinfo=startup)


def wait_for_host(host, folder):
    deadline = time.monotonic() + 70
    while time.monotonic() < deadline:
        if host.poll() is not None:
            raise RuntimeError(f"Host exited. See {folder / 'player.log'}")
        try:
            state = json.loads((folder / "state.json").read_text(encoding="utf-8-sig"))
            if state.get("connected") and state.get("players") == 1:
                return
        except (OSError, ValueError):
            pass  # The first snapshot may still be in flight.
        time.sleep(.2)
    raise TimeoutError(f"Host startup. See {folder / 'player.log'}")


def run(exe, pair, medium, port):
    host = start(exe, pair / "host", "host", medium, port)
    client = None
    try:
        wait_for_host(host, pair / "host")
        client = start(exe, pair / "client", "client", medium, port)
        if client.wait(timeout=160) or host.wait(timeout=30):
            raise RuntimeError(f"Trial failed. See player.log in {pair}/client and {pair}/host")
        print(pair / "client" / "windows.csv")
    finally:
        for process in (client, host):
            if process and process.poll() is None:
                process.terminate()
                process.wait()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player", type=Path, help="FishOrBeFished.exe from the Development ZIP")
    parser.add_argument("output", type=Path, help="a new directory for the two local sessions")
    parser.add_argument("--port", type=int, default=37939)
    options = parser.parse_args()
    exe = options.player.resolve(strict=True)
    root = options.output.resolve()
    root.mkdir(parents=True, exist_ok=False)
    for medium in ("dry", "water"):
        run(exe, root / medium, medium, options.port)
