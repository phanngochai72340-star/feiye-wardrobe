"""Assemble single-file Windows GUI installer by appending release ZIP payload to FeiyeSetup.exe."""
from pathlib import Path
import hashlib
import shutil
import struct
import sys
import zipfile

MAGIC = b"FEIYESET"
VERSION = "2.3.2"


def sha256_file(path: Path) -> str:
    with path.open("rb") as fp:
        return hashlib.file_digest(fp, "sha256").hexdigest()


def main() -> int:
    base = Path(__file__).resolve().parents[2]
    ver = sys.argv[1] if len(sys.argv) > 1 else VERSION
    stub = base / "制作" / "软件" / "dist_setup" / "FeiyeSetup.exe"
    payload = base / "绯夜·Windows桌面版.zip"
    out = base / f"绯夜·安装程序_{ver}.exe"

    if not stub.is_file() or stub.stat().st_size < 1_000_000:
        raise SystemExit(f"Missing or invalid setup stub: {stub}")
    if not payload.is_file() or payload.stat().st_size < 1_000_000:
        raise SystemExit(f"Missing or invalid release archive: {payload}")

    payload_hash = sha256_file(payload)
    zip_offset = stub.stat().st_size
    zip_len = payload.stat().st_size
    tmp = out.with_suffix(".tmp.exe")

    with tmp.open("wb") as dst:
        with stub.open("rb") as sfp:
            shutil.copyfileobj(sfp, dst, length=1024 * 1024)
        assert dst.tell() == zip_offset
        with payload.open("rb") as zfp:
            shutil.copyfileobj(zfp, dst, length=1024 * 1024)
        assert dst.tell() == zip_offset + zip_len
        dst.write(struct.pack("<q8s", zip_offset, MAGIC))

    # 回读尾标与内嵌载荷摘要，确保单文件安装器字节级完整。
    with tmp.open("rb") as fp:
        fp.seek(-16, 2)
        off_read, magic_read = struct.unpack("<q8s", fp.read(16))
        assert magic_read == MAGIC and off_read == zip_offset
        fp.seek(zip_offset)
        h = hashlib.sha256()
        rem = zip_len
        while rem > 0:
            chunk = fp.read(min(1024 * 1024, rem))
            if not chunk:
                break
            h.update(chunk)
            rem -= len(chunk)
        assert rem == 0 and h.hexdigest() == payload_hash

    tmp.replace(out)
    out_hash = sha256_file(out)
    print(f"installer ready {out.name} {out.stat().st_size} {out_hash} (stub={zip_offset}, payload={zip_len})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
