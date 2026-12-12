#!/usr/bin/env python3
"""Verify a staged WoD update bundle before publishing its manifest last."""
import argparse
import base64
import configparser
import ctypes
import fcntl
import hashlib
import os
from pathlib import Path
import shutil
import tarfile
import tempfile
import time
import xml.etree.ElementTree as ET
import zipfile

from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.asymmetric import padding, rsa


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("archive", type=Path)
    parser.add_argument("--channel", default="", help="Path below the update web root, e.g. releases/R1.0.3")
    args = parser.parse_args()
    staging = Path("/var/lib/wod-release-staging")
    staging.mkdir(mode=0o700, exist_ok=True)
    lock = (staging / "publish.lock").open("w")
    fcntl.flock(lock, fcntl.LOCK_EX)
    stage = Path(tempfile.mkdtemp(prefix="release-", dir=staging))
    with tarfile.open(args.archive, "r:gz") as archive:
        archive.extractall(stage, filter="data")
    public_parameters = ET.parse(Path(__file__).with_name("update-public-key.xml")).getroot()
    exponent = int.from_bytes(base64.b64decode(public_parameters.findtext("Exponent")), "big")
    modulus = int.from_bytes(base64.b64decode(public_parameters.findtext("Modulus")), "big")
    key = rsa.RSAPublicNumbers(exponent, modulus).public_key()
    for name in ("version", "preupdateexec", "updateexec"):
        key.verify(base64.b64decode((stage / (name + ".sig")).read_text()),
                   (stage / name).read_bytes(), padding.PKCS1v15(), hashes.SHA256())
    manifest = configparser.ConfigParser(interpolation=None, delimiters=("=",))
    manifest.optionxform = str
    manifest.read(stage / "version", encoding="utf-8")
    if int(manifest["Security"]["ValidUntil"]) <= time.time():
        raise ValueError("The signed manifest has expired")
    def release_file(relative):
        path = (stage / relative).resolve()
        if not path.is_relative_to(stage.resolve()) or path == stage.resolve():
            raise ValueError("Update path is outside the staging directory")
        return path

    for relative, info in manifest["FileVersions"].items():
        path = release_file(relative)
        if info.split(",")[0] != "sha256:" + digest(path):
            raise ValueError("File hash does not match the signed manifest: " + relative)
    if "Music Pack" in manifest["AddOns"] and manifest["AddOns"]["Music Pack"].split(",")[0] != "sha256:" + digest(stage / "thememd.mix"):
        raise ValueError("Music hash does not match the signed manifest")
    web_root = Path("/var/www/warofdawn")
    public = (web_root / args.channel).resolve()
    if not public.is_relative_to(web_root.resolve()):
        raise ValueError("Publication channel is outside the update web root")
    public.parent.mkdir(parents=True, exist_ok=True)
    current = configparser.ConfigParser(interpolation=None, delimiters=("=",))
    if (public / "version").exists():
        current.read(public / "version", encoding="utf-8")
        if int(manifest["Security"]["Sequence"]) < current.getint("Security", "Sequence", fallback=0):
            raise ValueError("Refusing to publish an older release")
    # Build a complete candidate without changing the currently served directory.
    candidate = Path(tempfile.mkdtemp(prefix=".wod-release-", dir=public.parent))
    if public.exists():
        shutil.copytree(public, candidate, copy_function=os.link, dirs_exist_ok=True)

    def publish_file(relative):
        source = release_file(relative)
        destination = candidate / relative
        if not destination.resolve().is_relative_to(candidate.resolve()):
            raise ValueError("Update path is outside the public directory")
        destination.parent.mkdir(parents=True, exist_ok=True)
        temporary = destination.with_name(destination.name + ".wod-new")
        shutil.copyfile(source, temporary)
        temporary.chmod(0o644)
        temporary.replace(destination)

    for relative in manifest["FileVersions"]:
        publish_file(relative)
    if "Music Pack" in manifest["AddOns"]:
        publish_file("thememd.mix")
    for name in ("preupdateexec", "preupdateexec.sig", "updateexec", "updateexec.sig", "version.sig"):
        publish_file(name)
    if manifest["FileVersions"]:
        bootstrap = candidate / "security-client.zip.new"
        with zipfile.ZipFile(bootstrap, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
            # Bootstrap media contains only client dependencies, not the full game.
            for relative in manifest["FileVersions"]:
                if relative.startswith(("Resources/Binaries", "Resources/Updater", "Resources/Translations",
                                        "Patches/")) or (relative.startswith("Resources/client") and "/" not in relative[10:]):
                    archive.write(stage / relative, relative)
            archive.write(stage / "version", "version")
            archive.write(stage / "version.sig", "version.sig")
        bootstrap.replace(candidate / "security-client.zip")
        checksum = candidate / "security-client.zip.sha256.new"
        checksum.write_text(digest(candidate / "security-client.zip") + "  security-client.zip\n")
        checksum.replace(candidate / "security-client.zip.sha256")
    # Verify the entire publication before making the new manifest visible.
    for relative, info in manifest["FileVersions"].items():
        if info.split(",")[0] != "sha256:" + digest(candidate / relative):
            raise ValueError("Published file hash mismatch: " + relative)
    publish_file("version")
    # Linux exchanges two populated directories atomically, including the manifest and signature.
    backup = Path("/var/backups/wod-updates") / (manifest["Security"]["Sequence"] + "-" + str(time.time_ns()))
    backup.parent.mkdir(parents=True, exist_ok=True)
    candidate.chmod(0o755)
    libc = ctypes.CDLL(None, use_errno=True)
    rename = libc.renameat2
    rename.argtypes = [ctypes.c_int, ctypes.c_char_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_uint]
    rename.restype = ctypes.c_int
    if public.exists():
        if rename(-100, os.fsencode(public), -100, os.fsencode(candidate), 2) != 0:
            raise OSError(ctypes.get_errno(), "Could not atomically activate the release")
        candidate.rename(backup)
        print("Previous release backup:", backup)
    else:
        candidate.rename(public)
    print("Signed release published:", manifest["Security"]["Sequence"], "files:", len(manifest["FileVersions"]))
    print("Update channel:", public)
    shutil.rmtree(stage)


if __name__ == "__main__":
    main()
