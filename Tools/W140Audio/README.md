# Mercedes W140 engine recordings

The S 600 uses 48 simulated loops from the project's M120-inspired 6.0 L V12 preset. The preset adapts the 60-degree V12 from Engine Simulator's `assets/engines/atg-video-2/11_merlin_v12.mr`. Both exhaust banks use the bundled `mild_exhaust_0` impulse. See the [license notices](../ZhiguliAudio/LICENSE.txt).

Use the [headroom-patched generator build](../ZhiguliAudio/README.md). From the repository root:

```powershell
$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/W140Audio/m120.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/W140Capture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry m120_audio_v12 --name MercedesM120 --module-id w140_m120 --sample-rate 48000 --idle-rpm 900 --force-idle-rpm 900 --rpms '900,1150,1450,1800,2200,2650,3150,3700,4300,4950,5500,6000' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle W140
```

The generator reserves 4% below its nominal redline, so this capture preset specifies 6250 RPM to include 6000 RPM. On import, the V12 profile tracks six firing pulses per revolution and aligns neighbouring loops before the game blends them.
