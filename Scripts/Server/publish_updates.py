#!/usr/bin/env python3
"""Verify a staged WoD update bundle before publishing its manifest last."""
import argparse
import base64
import configparser
import hashlib
from pathlib import Path
import shutil
import tarfile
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
    args = parser.parse_args()
    stage = Path("/var/lib/wod-release-staging")
    stage.mkdir(mode=0o700, exist_ok=True)
    with tarfile.open(args.archive, "r:gz") as archive:
        archive.extractall(stage, filter="data")
    public_parameters = ET.parse(Path(__file__).with_name("update-public-key.xml")).getroot()
    exponent = int.from_bytes(base64.b64decode(public_parameters.findtext("Exponent")), "big")
    modulus = int.from_bytes(base64.b64decode(public_parameters.findtext("Modulus")), "big")
    key = rsa.RSAPublicNumbers(exponent, modulus).public_key()
    for name in ("version", "preupdateexec", "updateexec"):
        key.verify(base64.b64decode((stage / (name + ".sig")).read_text()),
                   (stage / name).read_bytes(), padding.PKCS1v15(), hashes.SHA256())
    manifest = configparser.ConfigParser(interpolation=None)
    manifest.optionxform = str
    manifest.read(stage / "version", encoding="utf-8")
    if int(manifest["Security"]["ValidUntil"]) <= time.time():
        raise ValueError("The signed manifest has expired")
    for relative, info in manifest["FileVersions"].items():
        path = (stage / relative).resolve()
        if not path.is_relative_to(stage.resolve()):
            raise ValueError("Update path is outside the staging directory")
        if info.split(",")[0] != "sha256:" + digest(path):
            raise ValueError("File hash does not match the signed manifest: " + relative)
    if "Music Pack" in manifest["AddOns"] and manifest["AddOns"]["Music Pack"].split(",")[0] != "sha256:" + digest(stage / "thememd.mix"):
        raise ValueError("Music hash does not match the signed manifest")
    public = Path("/var/www/warofdawn")
    current = configparser.ConfigParser(interpolation=None)
    if (public / "version").exists():
        current.read(public / "version", encoding="utf-8")
        if int(manifest["Security"]["Sequence"]) < current.getint("Security", "Sequence", fallback=0):
            raise ValueError("Refusing to publish an older release")
    shutil.copytree(stage / "Resources", public / "Resources", dirs_exist_ok=True)
    for name in ("Kaleidoscope.dll", "Phobos.dll"):
        relative = "Patches/" + name
        if relative in manifest["FileVersions"]:
            (public / "Patches").mkdir(exist_ok=True)
            shutil.copyfile(stage / relative, public / relative)
    if "Music Pack" in manifest["AddOns"] and (not (public / "thememd.mix").exists() or digest(public / "thememd.mix") != digest(stage / "thememd.mix")):
        shutil.copyfile(stage / "thememd.mix", public / "thememd.mix")
    for name in ("preupdateexec", "preupdateexec.sig", "updateexec", "updateexec.sig", "version.sig"):
        shutil.copyfile(stage / name, public / name)
    bootstrap = public / "security-client.zip.new"
    with zipfile.ZipFile(bootstrap, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        for relative in manifest["FileVersions"]:
            archive.write(stage / relative, relative)
        archive.write(stage / "version", "version")
        archive.write(stage / "version.sig", "version.sig")
    bootstrap.replace(public / "security-client.zip")
    (public / "security-client.zip.sha256").write_text(digest(public / "security-client.zip") + "  security-client.zip\n")
    shutil.copyfile(stage / "version", public / "version.new")
    (public / "version.new").replace(public / "version")
    print("Signed release published:", manifest["Security"]["Sequence"], "files:", len(manifest["FileVersions"]))


if __name__ == "__main__":
    main()
