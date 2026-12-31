# Audi 80 B3 1.8 S Kat. PM

[Данные двигателя](https://www.audimanual.ru/en/80/B3-P/power/engine_4/specifikacii-dvigatelya) и [описание машины](../Audi80/README.md). Рядная четвёрка 1781 см³, 81 × 86,4 мм, порядок 1–3–4–2 с отрицательным направлением вращения стартера. Один выпуск с первичными трубами 15 дюймов. Холостой ход 850, отсечка 6150, верхняя петля 5904 об/мин. За основу взята структура [рядной четвёрки](../VAZ2109Audio/vaz21083.mr). При прокрутке 7,2 такта сжатия в секунду.

Длины каналов, фазы клапанов, звук стартера и впуска подобраны для симуляции. Верхнюю точку ограничивает генератор до 96 % от redline. Все 48 петель рассчитаны в Engine Simulator, выравниваются по фазе и получают один общий коэффициент усиления. Запуск берётся из start.wav этого же захвата.

## Повторная генерация

Из корня проекта в PowerShell с Python, NumPy и [генератором с запасом по уровню](../ZhiguliAudio/README.md). [Лицензии](../ZhiguliAudio/LICENSE.txt).

```powershell
$tool = (Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator').Path
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/Audi80Capture/master'
$preset = Resolve-Path 'Tools/Audi80Audio/pm.mr'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry pm_i4 --name Audi80 --module-id pm --start-crank .60 --start-catch .46 --start-settle 4 --sample-rate 48000 --idle-rpm 850 --force-idle-rpm 850 --rpms '850,1150,1450,1800,2200,2650,3150,3700,4300,4950,5500,5904' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle Audi80 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"
```

В Assets/Driving/Audio/Audi80/ используются Audi80 Engine.asset и PMStart.wav. При повторном импорте сохраняются GUID для префаба и фонотеки.
