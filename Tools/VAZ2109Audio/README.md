# ВАЗ-2109 с двигателем ВАЗ-21083

Для девятки выбран карбюраторный [ВАЗ-21083](https://otoba.ru/dvigatel/vaz/21083.html). Диаметр цилиндра 82 мм, ход 71 мм, объём 1499 см³, степень сжатия 9,9. При отрицательной скорости стартера порядок 1–3–4–2 задан углами 0°, 540°, 360° и 180° для цилиндров с первого по четвёртый.

За основу взят [четырёхцилиндровый пресет проекта](../GAZ3102Audio/zmz402.mr). См. [лицензии](../ZhiguliAudio/LICENSE.txt). Длины каналов, параметры клапанов и выпуска подобраны для синтеза. Сетка 900–6000 об/мин совпадает с диапазоном контроллера. Усиление основной гармоники в импортёре составляет 0,75 против 1,5 у классики, чтобы лучше слышались обертоны.

## Повторная генерация

Из корня проекта в PowerShell с Python, NumPy и [сборкой EngineAudioGenerator с запасом по уровню](../ZhiguliAudio/README.md) выполните

```powershell
$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/VAZ2109Audio/vaz21083.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/VAZ21083Capture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry vaz21083_i4 --name Samara --module-id vaz2109_21083 --sample-rate 48000 --idle-rpm 900 --force-idle-rpm 900 --rpms '900,1150,1450,1800,2200,2650,3150,3700,4300,4950,5500,6000' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle VAZ2109 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"
```

Импортёр создаёт 48 зацикленных записей и отдельный запуск VAZ21083Start.wav. При повторном импорте сохраняйте метафайлы Unity. Банк и запуск назначены префабу VAZ2109 Parked и распакованной милицейской машине в DamagePlayground.
