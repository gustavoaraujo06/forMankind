---
name: build
description: Run a Unity command-line build for ForMankind (StandaloneWindows64). Use /build to compile and produce a Windows executable.
disable-model-invocation: true
---

Run the Unity command-line build for this project targeting Windows standalone:

1. Find the Unity Editor executable. Common locations on Windows:
   - `C:\Program Files\Unity\Hub\Editor\6000.3.11f1\Editor\Unity.exe`
   - Check `C:\Program Files\Unity\Hub\Editor\` for the correct version folder.

2. Run the build:
```
"C:\Program Files\Unity\Hub\Editor\6000.3.11f1\Editor\Unity.exe" -batchmode -quit -projectPath "C:\DEV\freedomit\formankind" -buildTarget StandaloneWindows64 -buildWindows64Player "C:\DEV\freedomit\formankind\Build\ForMankind.exe" -logFile "C:\DEV\freedomit\formankind\Build\build.log"
```

3. After the build, check `Build\build.log` for errors or warnings.

4. Report: build success/failure, output path, and any errors found in the log.
