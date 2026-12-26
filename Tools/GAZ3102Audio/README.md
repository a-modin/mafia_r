# ГАЗ-3102 «Волга» с ЗМЗ-402.10

Для обеих версий машины выбран карбюраторный ЗМЗ-402.10, типичный для середины 1990-х. См. [историю модели](https://gaz24.ru/c117592/?page_id=1065) и [характеристики двигателя](https://www.uazbuka.ru/engine/eng_ZMZ-402.html).

В основе пресета лежит [четырёхцилиндровая модель проекта](../ZhiguliAudio/vaz2106.mr), см. [лицензии](../ZhiguliAudio/LICENSE.txt). Геометрия 92 × 92 мм даёт 2446 см³, объём камеры 84,94 см³ соответствует степени сжатия 8,2. Порядок работы 1–2–4–3. При отрицательной скорости стартера в этом пресете углы зажигания идут в обратном направлении (0, 540, 360, 180 градусов для цилиндров 1, 2, 4, 3). На оборот приходится два импульса выхлопа.

Сетка начинается на 650 об/мин и заканчивается на оборотах номинальной мощности 4500 об/мин. Предел 4800 об/мин задан для стенда с учётом запаса генератора. Это параметр симуляции. Расход карбюратора, профиль кулачков и выпуск подобраны для звуковой модели. Общая выпускная система с первичными трубами 14 дюймов использует импульс mild_exhaust_0.

## Повторная генерация

Нужны Python с NumPy и [EngineAudioGenerator с запасом по уровню](../ZhiguliAudio/README.md). Патч [capture-headroom.patch](../ZhiguliAudio/capture-headroom.patch) применяется перед компиляцией. Запуск из корня проекта в PowerShell.

```powershell
$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/GAZ3102Audio/zmz402.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/ZMZ402Capture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry zmz402_i4 --name Volga --module-id gaz3102_zmz402 --sample-rate 48000 --idle-rpm 650 --force-idle-rpm 650 --rpms '650,850,1100,1400,1750,2100,2500,2900,3300,3700,4100,4500' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle GAZ3102 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"
```

Генератор стабилизирует каждый режим 1,4 с, записывает 3,2 с и выбирает целые циклы. Импортёр выравнивает фазы соседних петель и применяет единый коэффициент усиления. В Unity банк GAZ3102 Engine содержит 48 петель mono PCM16, 48 кГц. GAZ3102 Taxi наследует настройки VehicleAudio у GAZ3102 Parked.

Для выхлопа ЗМЗ добавка к основной гармонике составляет 0,55, чтобы сохранить слышимыми обертоны. Отдельный ZMZ402Start.wav содержит первые 1,5 с start.wav с ослаблением до 34% и плавным затуханием. Дальнейший участок, где свободно вращающийся двигатель симулятора останавливается, не используется. VehicleAudio подмешивает устойчивый стендовый холостой ход с 53% до 87% длительности запуска.
