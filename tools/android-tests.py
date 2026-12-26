"""Run host-side Java checks with JDK 17 and the Android SDK. No network or emulator."""
import os, subprocess, tempfile
from pathlib import Path

project = Path(__file__).resolve().parents[1] / 'Android'
java = Path(os.environ['JAVA_HOME']) / 'bin'
sdk = Path(os.environ.get('ANDROID_HOME', '.'))
android = Path(os.environ.get('MC_ANDROID_JAR', sdk / 'platforms/android-35/android.jar')).resolve()
if not android.is_file():
    raise SystemExit("Set ANDROID_HOME or MC_ANDROID_JAR to the Android 35 SDK jar")
tests = sorted((project / 'tests').glob('Test*.java'))
with tempfile.TemporaryDirectory() as target:
    def run(tool, *args):
        exe = java / (tool + ('.exe' if os.name=='nt' else ''))
        subprocess.run([str(exe), *map(str,args)],check=True)
    run('javac','-encoding','UTF-8','-source','8','-target','8','-bootclasspath',android,
        '-d',target,*sorted((project/'app/src/main/java').rglob('*.java')))
    cp = os.pathsep.join((target,str(android)))
    run('javac','-encoding','UTF-8','-cp',cp,'-d',target,*tests)
    for t in tests:
        print(t.stem,flush=True)
        run('java','-cp',cp,'ua.minicast.'+t.stem)
