# BMW E34 525i · M50B25

Префаб `Assets/Driving/Models/BMW_E34/BMW E34 Parked.prefab` использует имеющийся банк `Assets/Driving/Audio/BMW_E34/BMW_E34 Engine.asset` и запись запуска `M50B25Start.wav`. В Unity обе ссылки хранятся на компоненте `VehicleAudio`.

## Повторная генерация

В `m50b25.mr` задана рядная шестёрка 2494 см³ с диаметром цилиндра 84 мм, ходом поршня 75 мм, порядком работы 1–5–3–6–2–4 и ограничителем 6550 об/мин. Профиль выхлопа использует `mild_exhaust_0`. Для этого банка нижняя точка 750 об/мин, верхняя 6000 об/мин. На каждой из 12 точек записываются нагрузки 0, 28, 62 и 100 %.

Собери EngineAudioGenerator с [патчем запаса уровня](../ZhiguliAudio/capture-headroom.patch) по [инструкции](../ZhiguliAudio/README.md). Для импорта нужен Python с NumPy. Выполни в PowerShell из корня проекта.

```powershell
$tool = Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator'
$preset = Resolve-Path 'Tools/BMWAudio/m50b25.mr'
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/M50B25Capture/master'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry m50b25_i6 --name BMW525i --module-id e34_m50b25 --start-crank 0.58 --start-catch 0.44 --start-settle 4 --sample-rate 48000 --idle-rpm 750 --force-idle-rpm 750 --rpms '750,1000,1300,1650,2050,2500,3000,3500,4100,4750,5400,6000' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle BMW_E34 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"
```

Импортёр использует три импульса на оборот, совмещает фазы петель и выравнивает уровень всего банка. Формат WAV mono PCM 16 бит, 48 кГц. В редакторе Unity запусти `EngineSoundBankTests` и `BmwE34Tests` для проверки петель и префаба.

## Настройка машины

Ориентир для массы, мощности, момента и динамики взят из [спецификации 525i Executive 1994](https://www.engineindetail.com/pa/bmw-525i-executive-1994). Момент на каждом заднем колесе в первой передаче учитывает передаточное отношение и потери трансмиссии. Кривая нормирована к 250 Н·м при 4200 об/мин. Сравнивай разгон на ровном покрытии с выключенным ручным тормозом. На снегу результат зависит от сцепления.

Палитра содержит 15 цветов из [таблицы E34](https://www.e34wiki.de/index.php/Farbcodes). Оттенки подобраны для игрового освещения. В разных комплектациях и модельных годах наборы отличались.
