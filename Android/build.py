"""Offline build, Python 3.10+, JDK 17 and the Android 35 platform/build tools.
No Gradle, Maven libraries or network access. Generates a fresh TEST signing key
unless you supply an existing key using the documented environment variables.
"""
import os
import pathlib
import secrets
import shutil
import subprocess
import tempfile
import zipfile

P = pathlib.Path
src = P(__file__).resolve().parent / "app/src/main"
sdk = P(os.environ.get("ANDROID_HOME", "."))
tools = P(os.environ.get("MC_BUILD_TOOLS", sdk / "build-tools/35.0.0")).resolve()
android = P(os.environ.get("MC_ANDROID_JAR", sdk / "platforms/android-35/android.jar")).resolve()
java = P(os.environ["JAVA_HOME"]).resolve() / "bin"
suffix = ".exe" if os.name == "nt" else ""
output = P(os.environ.get("MC_OUTPUT", "MiniCast-Android-test.apk")).resolve()
output.parent.mkdir(exist_ok=True, parents=True)
if not android.is_file() or not (tools / "lib/d8.jar").is_file():
    raise SystemExit("Missing Android SDK 35. See README.md")

def run(*items):
    subprocess.run([str(x) for x in items], check=True)

def j(tool, *args):
    run(java / (tool + suffix), *args)

with tempfile.TemporaryDirectory() as tmp:
    base = P(tmp)
    compiled, dex = base / "classes", base / "dex"
    compiled.mkdir()
    dex.mkdir()
    aapt = tools / ("aapt2" + suffix)
    run(aapt, "compile", "--dir", src / "res", "-o", base / "res.zip")
    run(aapt, "link", "-I", android, "--manifest", src / "AndroidManifest.xml",
        "--min-sdk-version", "29", "--target-sdk-version", "35",
        "-o", base / "raw.apk", base / "res.zip")
    j("javac", "-encoding", "UTF-8", "-source", "8", "-target", "8", "-bootclasspath", android,
      "-d", compiled, *sorted((src / "java").rglob("*.java")))
    j("jar", "cf", base / "compiled.jar", "-C", compiled, ".")
    j("java", "-cp", tools / "lib/d8.jar", "com.android.tools.r8.D8",
      "--release", "--min-api", "29", "--lib", android,
      "--output", dex, base / "compiled.jar")
    with zipfile.ZipFile(base / "raw.apk", "a") as archive:
        archive.write(dex / "classes.dex", "classes.dex", compress_type=zipfile.ZIP_DEFLATED)
    run(tools / ("zipalign" + suffix), "-p", "4", base / "raw.apk", base / "aligned.apk")
    if "MC_KEYSTORE" in os.environ:
        key = P(os.environ["MC_KEYSTORE"]).resolve()
        assert key.exists() and os.environ.get("MC_PASSWORD"), "Set MC_PASSWORD"
    else:
        os.environ["MC_PASSWORD"] = secrets.token_hex(24)
        key = base / "temp.p12"
        j("keytool", "-genkeypair", "-storetype", "PKCS12", "-keystore", key, "-storepass:env",
          "MC_PASSWORD", "-keyalg", "RSA", "-keysize", "3072", "-alias", "minicast",
          "-validity", "3650", "-dname", "CN=MiniCast Local Test")
    signer = tools / "lib/apksigner.jar"
    j("java", "-jar", signer, "sign", "--ks", key, "--ks-pass", "env:MC_PASSWORD",
      "--v4-signing-enabled", "false", "--out", base / "app.apk", base / "aligned.apk")
    j("java", "-jar", signer, "verify", "--verbose", "--print-certs", base / "app.apk")
    run(tools / ("zipalign" + suffix), "-c", "4", base / "app.apk")
    shutil.copyfile(base / "app.apk", output)
    print(output)
