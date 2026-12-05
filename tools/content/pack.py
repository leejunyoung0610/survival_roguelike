#!/usr/bin/env python3
"""
Content versions for the game data (remote card packs without an app update).

  python3 tools/content/pack.py manifest            # (re)write data/content.json; bumps the version if files changed
  python3 tools/content/pack.py manifest --check    # fail if content.json is stale (used by check_all.sh)
  python3 tools/content/pack.py keygen              # RSA-2048 key: private → ~/.lovesurvival/content_key.pem (never in git),
                                                    #   public → data/remote.json (shipped in the app)
  python3 tools/content/pack.py publish dist/content [--min-app 0.2.0]
                                                    # signed copy for a static host: content.json + content.json.sig + files
  python3 tools/content/pack.py verify dist/content # check a published folder the way the app does (signature + hashes)

Hosting: any static file host works (GitHub Pages, S3/R2, Firebase Hosting). Point remote.json "contentUrl" at the
folder. The app downloads in the background, verifies everything, and switches on the next launch; if anything is
wrong it keeps using what it has (bundled data at worst).
"""
import base64
import datetime
import hashlib
import json
import os
import shutil
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DATA = os.path.join(ROOT, "unity", "Assets", "StreamingAssets", "data")
KEY_DIR = os.path.expanduser(os.environ.get("LOVESURVIVAL_KEYS", "~/.lovesurvival"))
KEY_PATH = os.path.join(KEY_DIR, "content_key.pem")


def data_files(data_dir):
    m = json.load(open(os.path.join(data_dir, "manifest.json"), encoding="utf-8"))
    files = ["manifest.json", m["config"], m["herGen"], m["actions"], m["routines"], m["places"], m["items"],
             m["endings"], m["beats"]]
    if m.get("haptics"):
        files.append(m["haptics"])
    if m.get("scenarios"):
        files.append(m["scenarios"])
    files += m["cards"]
    for lang, lst in m["strings"].items():
        files += lst
    return files


def sha256(path):
    return hashlib.sha256(open(path, "rb").read()).hexdigest()


def build_manifest(data_dir, version, min_app):
    files = []
    for rel in data_files(data_dir):
        p = os.path.join(data_dir, rel)
        files.append({"path": rel, "sha256": sha256(p), "bytes": os.path.getsize(p)})
    return {"schema": 1, "version": version, "minApp": min_app,
            "created": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "files": files}


def manifest_cmd(check=False, data_dir=DATA):
    path = os.path.join(data_dir, "content.json")
    old = json.load(open(path, encoding="utf-8")) if os.path.exists(path) else None
    version = old["version"] if old else 1
    min_app = old.get("minApp", "0.1.0") if old else "0.1.0"
    new = build_manifest(data_dir, version, min_app)
    same = old is not None and [(f["path"], f["sha256"]) for f in old["files"]] == [(f["path"], f["sha256"]) for f in new["files"]]
    if same:
        print(f"✓ content.json up to date (version {version}, {len(new['files'])} files)")
        return 0
    if check:
        changed = [f["path"] for f in new["files"] if not old or {x["path"]: x["sha256"] for x in old["files"]}.get(f["path"]) != f["sha256"]]
        print(f"✗ content.json is stale — changed: {', '.join(changed[:6])} — run: python3 tools/content/pack.py manifest")
        return 1
    if old:
        new["version"] = version + 1
    with open(path, "w", encoding="utf-8") as f:
        json.dump(new, f, ensure_ascii=False, indent=1)
        f.write("\n")
    print(f"wrote content.json version {new['version']} ({len(new['files'])} files)")
    return 0


def keygen():
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.asymmetric import rsa
    if os.path.exists(KEY_PATH) and "--force" not in sys.argv:
        print(f"key exists: {KEY_PATH} (use --force to replace — old published packs stop verifying)")
    else:
        os.makedirs(KEY_DIR, exist_ok=True)
        key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        pem = key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())
        fd = os.open(KEY_PATH, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
        with os.fdopen(fd, "wb") as f:
            f.write(pem)
        print("private key →", KEY_PATH, "(back it up; never commit it)")
    key = load_key()
    write_public(key.public_key())
    return 0


def load_key(path=KEY_PATH):
    from cryptography.hazmat.primitives import serialization
    return serialization.load_pem_private_key(open(path, "rb").read(), password=None)


def b64int(n):
    raw = n.to_bytes((n.bit_length() + 7) // 8, "big")
    return base64.b64encode(raw).decode()


def write_public(pub, data_dir=DATA):
    nums = pub.public_numbers()
    path = os.path.join(data_dir, "remote.json")
    cfg = json.load(open(path, encoding="utf-8")) if os.path.exists(path) else {}
    cfg.setdefault("schema", 1)
    cfg.setdefault("contentUrl", "")
    cfg["publicKey"] = {"modulus": b64int(nums.n), "exponent": b64int(nums.e)}
    with open(path, "w", encoding="utf-8") as f:
        json.dump(cfg, f, ensure_ascii=False, indent=1)
        f.write("\n")
    print("public key →", path)


def sign(data, key):
    from cryptography.hazmat.primitives import hashes
    from cryptography.hazmat.primitives.asymmetric import padding
    return key.sign(data, padding.PKCS1v15(), hashes.SHA256())


def publish(out_dir, key_path=KEY_PATH, min_app=None, data_dir=DATA):
    if manifest_cmd(check=True, data_dir=data_dir):
        print("  (publishing exactly what the app bundles: update content.json first)")
        return 1
    m = json.load(open(os.path.join(data_dir, "content.json"), encoding="utf-8"))
    if min_app:
        m["minApp"] = min_app
    key = load_key(key_path)
    os.makedirs(out_dir, exist_ok=True)
    for f in m["files"]:
        dst = os.path.join(out_dir, f["path"])
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copyfile(os.path.join(data_dir, f["path"]), dst)
    body = (json.dumps(m, ensure_ascii=False, indent=1) + "\n").encode("utf-8")
    open(os.path.join(out_dir, "content.json"), "wb").write(body)
    open(os.path.join(out_dir, "content.json.sig"), "wb").write(base64.b64encode(sign(body, key)))
    print(f"published content version {m['version']} (minApp {m['minApp']}, {len(m['files'])} files) → {out_dir}")
    return 0


def verify(folder, data_dir=DATA):
    from cryptography.exceptions import InvalidSignature
    from cryptography.hazmat.primitives import hashes
    from cryptography.hazmat.primitives.asymmetric import padding, rsa
    cfg = json.load(open(os.path.join(data_dir, "remote.json"), encoding="utf-8"))
    pk = cfg.get("publicKey") or {}
    if not pk.get("modulus"):
        print("✗ remote.json has no public key — run keygen")
        return 1
    n = int.from_bytes(base64.b64decode(pk["modulus"]), "big")
    e = int.from_bytes(base64.b64decode(pk.get("exponent") or "AQAB"), "big")
    pub = rsa.RSAPublicNumbers(e, n).public_key()
    body = open(os.path.join(folder, "content.json"), "rb").read()
    sig = base64.b64decode(open(os.path.join(folder, "content.json.sig"), "rb").read())
    try:
        pub.verify(sig, body, padding.PKCS1v15(), hashes.SHA256())
    except InvalidSignature:
        print("✗ signature does not match remote.json's public key")
        return 1
    m = json.loads(body)
    for f in m["files"]:
        p = os.path.join(folder, f["path"])
        if not os.path.exists(p) or sha256(p) != f["sha256"]:
            print("✗ file missing or changed:", f["path"])
            return 1
    print(f"✓ {folder}: signature OK, {len(m['files'])} files match (version {m['version']})")
    return 0


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    opt = lambda name: sys.argv[sys.argv.index(name) + 1] if name in sys.argv else None
    if not args:
        print(__doc__)
        return 2
    cmd = args[0]
    if cmd == "manifest":
        return manifest_cmd(check="--check" in sys.argv)
    if cmd == "keygen":
        return keygen()
    if cmd == "publish":
        return publish(args[1] if len(args) > 1 else os.path.join(ROOT, "dist", "content"),
                       key_path=opt("--key") or KEY_PATH, min_app=opt("--min-app"))
    if cmd == "verify":
        return verify(args[1] if len(args) > 1 else os.path.join(ROOT, "dist", "content"))
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main())
