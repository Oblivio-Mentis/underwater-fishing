"""Record the NEREID walking and pressure-lock test using independent Windows players."""
import argparse
import json
from pathlib import Path
import socket
import subprocess
import time
import uuid


def run(player, output, crew, full_hd=False):
    player = player.resolve(strict=True)
    output = output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as socket_probe:
        socket_probe.bind(("127.0.0.1", 0))
        port = str(socket_probe.getsockname()[1])
    common = [
        "-noaudio", "-force-d3d11", "-screen-fullscreen", "0", "-screen-width", "1280",
        "-screen-height", "720", "-job-worker-count", "2", "-raid-local-port", port,
        "-nereid-tour", str(output), "-nereid-tour-peers", str(crew),
    ]
    if full_hd:
        common[common.index("-screen-width") + 1] = "1920"
        common[common.index("-screen-height") + 1] = "1080"
        common.append("-nereid-art-pairs")
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = subprocess.SW_HIDE
    processes = []

    def launch(name, role_args):
        processes.append(subprocess.Popen(
            [str(player), *common, *role_args, "-raid-profile", str(uuid.uuid4()),
             "-logFile", str(output / (name + ".log"))],
            cwd=player.parent, startupinfo=startup))

    try:
        launch("owner", ["-raid-host", "-raid-save", str(output / "campaign.json")])
        deadline = time.monotonic() + 75
        while time.monotonic() < deadline:
            log = output / "owner.log"
            if log.exists() and "Local server is started for Tugboat" in log.read_text(encoding="utf8", errors="replace"):
                break
            if processes[0].poll() is not None:
                raise RuntimeError("The host stopped before it opened its LAN port.")
            time.sleep(.25)
        else:
            raise TimeoutError("The host did not open the LAN port.")
        for seat in range(1, crew):
            launch("client-" + str(seat), ["-raid-client", "-batchmode", "-nographics"])
        processes[0].wait(timeout=385)
        reports = [output / "host.json", *sorted(output.glob("peer-*.json"))]
        if len(reports) != crew:
            raise RuntimeError("Missing per-owner reports from the crew.")
        for path in reports:
            report = json.loads(path.read_text(encoding="utf-8-sig"))
            if report["status"] != "passed":
                raise RuntimeError(f"{path.name} — {report['step']} — {report['error']}")
        print(f"{crew} owners completed the tour. Evidence: {output}")
    finally:
        for process in processes:
            if process.poll() is None:
                process.terminate()
            process.wait(timeout=10)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player", type=Path)
    parser.add_argument("output", type=Path, help="New directory for the disposable campaign and footage")
    parser.add_argument("--crew", type=int, choices=(1, 2, 3, 4), default=4)
    parser.add_argument("--full-hd", action="store_true", help="Record the art-review pairs in 1920x1080.")
    arguments = parser.parse_args()
    run(arguments.player, arguments.output, arguments.crew, arguments.full_hd)
