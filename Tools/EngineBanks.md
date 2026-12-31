# Standalone vehicle audio

These are synthesized sound designs using Engine Simulator. Vehicle choices are period references, with no city registration data implied. The Toyota uses a combustion approximation with additional diesel and turbo layers. The ZAZ has a separate fan component baked into the loops.

| Folder | Engine | Idle / highest loop (rpm) |
| --- | --- | --- |
| BMW_E34 | 525i M50B25 petrol I6 | 750 / 6000 |
| UAZ31512 | UAZ-31512 and UAZ-2206 Bukhanka, UMZ-4178 petrol I4 | 700 / 4000 |
| [Zil130](Zil130Audio/README.md) | ZIL-130 petrol V8 | 500 / 3200 |
| [Kamaz4310](Kamaz4310Audio/README.md) | KamAZ-740 naturally aspirated diesel V8 (combustion approximation) | 600 / 2600 |
| LC80 | HDJ80 1HD-FT turbo diesel I6 | 700 / 4100 |
| ZAZ968M | MeMZ-968 air-cooled petrol V4 | 800 / 4200 |
| [Audi80](Audi80Audio/README.md) | 80 B3 1.8 S PM petrol I4 | 850 / 5904 |
| [ZJ](ZJAudio/README.md) | Grand Cherokee Magnum 5.2 petrol V8 | 700 / 5040 |

From Assets/Driving/Audio/<folder>, assign the Engine asset to VehicleAudio.engineBank and the Start WAV to VehicleAudio.ignitionClip. Set VehicleController.idleRpm to the first speed above. Each bank uses 12 speeds and 4 loads.

The [UAZ-2206 minibus](https://uazbuka.ru/files/Model_range_2005.pdf#page=21) with the UMZ-4178 uses the same [engine preset](UAZ31512Audio/umz4178.mr), 48 loops and starter as the UAZ-31512. The library lists both vehicles in one entry per category. Body and exhaust routing differences are not modeled separately.

## Regeneration

Run from the repository root in PowerShell with the local Zhiguli capture generator built, its runtime assets installed, and Python with NumPy available. The capture workspace under Artifacts is local. See Tools/ZhiguliAudio for the importer and licensing.

```powershell
$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/BMWAudio/m50b25.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/M50B25Capture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry m50b25_i6 --name BMW525i --module-id e34_m50b25 --start-crank 0.58 --start-catch 0.44 --start-settle 4 --sample-rate 48000 --idle-rpm 750 --force-idle-rpm 750 --rpms '750,1000,1300,1650,2050,2500,3000,3500,4100,4750,5400,6000' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle BMW_E34 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"

$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/UAZ31512Audio/umz4178.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/UMZ4178Capture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry umz4178_i4 --name UAZ31512 --module-id uaz31512_umz4178 --start-crank 0.74 --start-catch 0.62 --start-settle 4 --sample-rate 48000 --idle-rpm 700 --force-idle-rpm 700 --rpms '700,850,1050,1300,1600,1900,2250,2600,2950,3300,3650,4000' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle UAZ31512 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"

$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/LC80Audio/hdft.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/HD80Capture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry hdft_i6 --name LandCruiser80 --module-id lc80_1hdft --start-crank 0.82 --start-catch 0.53 --start-settle 4 --sample-rate 48000 --idle-rpm 700 --force-idle-rpm 700 --rpms '700,900,1100,1350,1600,1900,2200,2550,2900,3300,3700,4100' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle LC80 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"

$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/ZAZ968MAudio/memz968.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/MeMZ968Capture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry memz968_v4 --name ZAZ968M --module-id zaz968m_memz968 --start-crank 0.69 --start-catch 0.52 --start-settle 4 --sample-rate 48000 --idle-rpm 800 --force-idle-rpm 800 --rpms '800,950,1150,1400,1700,2000,2350,2700,3050,3400,3800,4200' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle ZAZ968M --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"
```
