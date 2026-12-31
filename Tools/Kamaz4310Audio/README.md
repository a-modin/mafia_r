# КамАЗ-4310 · атмосферный дизель КамАЗ-740

[Параметры КамАЗ-740](https://banga.ua/pages/gruzovie-sng/kamaz/tehnicheskaya-dokumentatsiya-kamaz/kamaz-3-soderzhaniye/kamaz-3-gl3-04-01), 10,86 л, 120 × 120 мм, степень сжатия 17. Холостой ход 600 об/мин, верхняя рабочая точка 2600 об/мин.

Угол между рядами 90°, порядок работы 1–5–4–2–6–3–7–8. Цилиндры 1–4 стоят в первом ряду, 5–8 во втором. Для сборки использована структура [пресета V8](../ZJAudio/magnum52.mr). Камера сгорания рассчитана по степени сжатия. Массы, фазы клапанов, длины каналов и характеристики стартера подобраны для симуляции. Две ветви выпуска длиной 96 и 110 дюймов. Сгорание дизельного топлива приближённо воспроизводит модель с зажиганием Engine Simulator. При импорте к восьми импульсам рабочего цикла привязан стук впрыска. Шум турбины отсутствует. Прокрутка 1,14 с при 9,6 такта сжатия в секунду, клип 2,55 с.

Технический параметр redline равен 2709 об/мин, поскольку генератор ограничивает сетку 96 % этого значения. Обе ветви используют mild_exhaust_0. Импортёр выравнивает фазы соседних режимов и применяет общий коэффициент усиления ко всем 48 петлям. Запуск берётся из start.wav этого же захвата.

[Банк](../../Assets/Driving/Audio/Kamaz4310/Kamaz4310%20Engine.asset) · [Запуск](../../Assets/Driving/Audio/Kamaz4310/KamAZ740Start.wav)

## Повторная генерация

Запусти из корня проекта в PowerShell. Нужны Python с NumPy и [EngineAudioGenerator с запасом по уровню](../ZhiguliAudio/README.md). [Условия использования](../ZhiguliAudio/LICENSE.txt). Генератор записывает служебный файл в runtime, поэтому при общей папке runtime запускай команды последовательно.

```powershell
$tool = (Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator').Path
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/Kamaz4310Capture/master'
$preset = Resolve-Path 'Tools/Kamaz4310Audio/kamaz740.mr'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry kamaz740_v8 --name Kamaz4310 --module-id kamaz740 --start-crank 1.14 --start-catch .57 --start-settle 4 --sample-rate 48000 --idle-rpm 600 --force-idle-rpm 600 --rpms '600,750,900,1050,1200,1375,1550,1750,1950,2150,2375,2600' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle Kamaz4310 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"
```
