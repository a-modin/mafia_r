# Jeep Grand Cherokee ZJ Limited 5.2 V8

[Руководство Jeep](https://jeepzj.co.uk/manuals/service-manual-1996/engine.html) и [размеры цилиндров](https://shop.asp-eberle.com/media/technik/FACTS.ENGINESPECS/files/assets/common/downloads/publication.pdf#page=12). Magnum 5.2, V8 90°, 99,3 × 84 мм, порядок 1–8–4–3–6–5–7–2. Ноль цикла в пресете приходится на второй цилиндр. Две ветви выпуска 73 и 85 дюймов моделируют разный путь до общего выхлопа. Холостой ход 700, отсечка 5250, верхняя петля 5040 об/мин. За основу взята структура [двухрядного пресета](../W140Audio/m120.mr), коленвал, фазы, зажигание и выпуск настроены под Magnum. При прокрутке 12 тактов сжатия в секунду.

Длины каналов, фазы клапанов, звук стартера и впуска подобраны для симуляции. Верхнюю точку ограничивает генератор до 96 % от redline. Все 48 петель рассчитаны в Engine Simulator, выравниваются по фазе и получают один общий коэффициент усиления. Запуск берётся из start.wav этого же захвата.

## Повторная генерация

Из корня проекта в PowerShell с Python, NumPy и [генератором с запасом по уровню](../ZhiguliAudio/README.md). [Лицензии](../ZhiguliAudio/LICENSE.txt).

```powershell
$tool = (Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator').Path
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/ZJCapture/balanced'
$preset = Resolve-Path 'Tools/ZJAudio/magnum52.mr'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry magnum52_v8 --name ZJ --module-id magnum52 --start-crank .71 --start-catch .53 --start-settle 4 --sample-rate 48000 --idle-rpm 700 --force-idle-rpm 700 --rpms '700,950,1250,1550,1900,2300,2750,3200,3700,4200,4650,5040' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle ZJ --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"
```

В Assets/Driving/Audio/ZJ/ используются ZJ Engine.asset и Magnum52Start.wav. При повторном импорте сохраняются GUID для префаба и фонотеки.
