"""Build the release zips from bin/Release.

usage: python tools/pack.py <BepInEx_win_x64_5.4.23.6.zip> <version>

The BepInEx zip comes from https://github.com/BepInEx/BepInEx/releases (v5.4.23.6, win x64,
SHA-256 6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755). It is copied into the
"with-BepInEx" zip unmodified.
"""
import hashlib
import os
import sys
import zipfile

BEPINEX_SHA256 = "6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755"

repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
bep, ver = sys.argv[1], sys.argv[2]


def sha256(path):
    return hashlib.sha256(open(path, "rb").read()).hexdigest()


if sha256(bep) != BEPINEX_SHA256:
    sys.exit("BepInEx zip hash mismatch: expected the official 5.4.23.6 win x64 release")

dist = os.path.join(repo, "dist")
os.makedirs(dist, exist_ok=True)
dll = os.path.join(repo, "bin", "Release", "netstandard2.1", "TsdByok.dll")
P = "BepInEx/plugins/TsdByok/"
mod = [(dll, P + "TsdByok.dll")] + [(os.path.join(repo, f), P + f) for f in ("README.md", "LICENSE", "CHANGELOG.md")]
notices = [(os.path.join(repo, "THIRD_PARTY_NOTICES.txt"), P + "THIRD_PARTY_NOTICES.txt")]


def write(path, with_bepinex, files):
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        if with_bepinex:
            with zipfile.ZipFile(bep) as b:
                for info in b.infolist():
                    z.writestr(info, b.read(info.filename))
        for src, arc in files:
            z.write(src, arc)
    print(f"{os.path.basename(path)}  {os.path.getsize(path)} bytes  sha256 {sha256(path)}")


write(os.path.join(dist, f"TsdByok-{ver}-with-BepInEx.zip"), True, mod + notices)
write(os.path.join(dist, f"TsdByok-{ver}-mod-only.zip"), False, mod)
