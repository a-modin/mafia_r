# Zhiguli engine recordings

The VAZ-2107 in Unity plays a bank rendered from the project's VAZ-2106 audio preset. The preset adapts the [Honda B18C5 example](https://github.com/ange-yaghi/engine-sim/blob/85f7c3b959a908ed5232ede4f1a4ac7eafe6b630/assets/engines/atg-video-1/05_honda_vtec.mr) and uses the bundled `mild_exhaust_0` impulse. Engine Simulator is by Ange Yaghi. The offline generator is by Vangardo. See [the license notices](LICENSE.txt).

Use a private build of the [offline generator](https://github.com/Vangardo/engine-sim-unity-audio) with [capture-headroom.patch](capture-headroom.patch) applied before compiling. The patch lowers the synth's master gain before conversion to 16-bit samples. Normalizing the completed bank preserves the transients. The importer requires NumPy. Run from the project root and set `$tool` to this build.

```powershell
$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/ZhiguliAudio/vaz2106.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/ZhiguliCapture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry honda_vtec_i4 --name Zhiguli --module-id vaz2106 --sample-rate 48000 --idle-rpm 900 --force-idle-rpm 900 --rpms '900,1150,1450,1800,2200,2650,3150,3700,4300,4950,5500,6000' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank
```

The preset's nominal redline allows the generator to capture 6000 RPM on the dynamometer. The ignition limiter remains at 6200 RPM. The importer uses the capture impulse to reduce its fixed resonance and bring out the four-cylinder firing rhythm. It matches exhaust phase between neighbouring recordings and applies one peak adjustment across the bank. Use `--impulse PATH` if the capture runtime is installed elsewhere.
