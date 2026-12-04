"""Stage the isolated Windows Unity A/B lab from Valve's unmodified 4.8.1 download."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import tarfile
import tempfile
import urllib.request
import zipfile

DIGEST = "9b7e3689561670e6b4b8e0c579a2d951bb4a0589f7d46c23bc9df923d62940f0"
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("sdk", type=Path, help="Valve steamaudio_unity_4.8.1.zip")
parser.add_argument("project", type=Path, help="New directory outside the game repository")
args = parser.parse_args()
here = Path(__file__).resolve().parent
repo = here.parents[1]
lab = args.project.resolve()
if lab == repo or repo in lab.parents or lab.exists():
    parser.error("Choose a new project directory outside the game repository")
with args.sdk.open("rb") as source:
    if hashlib.file_digest(source, "sha256").hexdigest() != DIGEST:
        parser.error("Unexpected Steam Audio package digest")
(lab / "Assets/Editor").mkdir(parents=True)
(lab / "Assets/Resources").mkdir()
(lab / "ProjectSettings").mkdir()
(lab / "Packages").mkdir()
with zipfile.ZipFile(args.sdk) as archive:
    with tempfile.TemporaryFile() as package:
        with archive.open("steamaudio_unity/unity/SteamAudio.unitypackage") as compressed:
            shutil.copyfileobj(compressed, package)
        package.seek(0)
        # Unity packages index each file by GUID. Only extract the asset and its importer metadata.
        with tarfile.open(fileobj=package, mode="r:gz") as assets:
            for info in assets.getmembers():
                if not info.name.endswith("/pathname"):
                    continue
                path = Path(assets.extractfile(info).read().decode().strip("\x00\n"))
                if not path.parts or path.parts[0] != "Assets" or ".." in path.parts:
                    raise ValueError(f"Unexpected asset path: {path}")
                for member, target in (("asset", lab / path), ("asset.meta", lab / (str(path) + ".meta"))):
                    try:
                        item = assets.getmember(info.name.rsplit("/", 1)[0] + "/" + member)
                    except KeyError:
                        continue
                    if item.isfile():
                        target.parent.mkdir(parents=True, exist_ok=True)
                        with assets.extractfile(item) as src, target.open("wb") as dst:
                            shutil.copyfileobj(src, dst)
    (lab / "SteamAudio-THIRDPARTY.md").write_bytes(archive.read("steamaudio_unity/THIRDPARTY.md"))
license_url = "https://raw.githubusercontent.com/ValveSoftware/steam-audio/v4.8.1/LICENSE.md"
with urllib.request.urlopen(license_url, timeout=30) as response:
    license_text = response.read()
if hashlib.sha256(license_text).hexdigest() != "cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30":
    raise ValueError("Unexpected Valve license digest")
(lab / "SteamAudio-LICENSE.md").write_bytes(license_text)
shutil.copyfile(repo / "ProjectSettings/ProjectVersion.txt", lab / "ProjectSettings/ProjectVersion.txt")
for source, dest in [
    (here / "BuildLab.cs", "Assets/Editor/BuildLab.cs"),
    (here / "SpatialAB.cs", "Assets/SpatialAB.cs"),
    (repo / "Assets/_Game/UI/Overhaul/Audio/GameAudio.mixer", "Assets/Resources/GameAudio.mixer"),
    (repo / "Assets/_Game/Network/Voice/Core/VoicePcm.cs", "Assets/VoicePcm.cs"),
    (repo / "Assets/_Game/Network/Voice/VoicePcmSource.cs", "Assets/VoicePcmSource.cs"),
]:
    shutil.copyfile(source, lab / dest)
audio = (repo / "ProjectSettings/AudioManager.asset").read_text()
audio = "\n".join("  m_SpatializerPlugin: Steam Audio Spatializer" if line.lstrip().startswith("m_SpatializerPlugin:") else line for line in audio.split("\n"))
audio = audio.replace("m_AmbisonicDecoderPlugin: ", "m_AmbisonicDecoderPlugin: Steam Audio Ambisonic Decoder")
(lab / "ProjectSettings/AudioManager.asset").write_text(audio)
modules = ("audio", "physics", "imgui", "terrain", "xr", "jsonserialize")
(lab / "Packages/manifest.json").write_text(json.dumps({
    "dependencies": {"com.unity.modules." + name: "1.0.0" for name in modules}
}))
print(lab)
