# ЗИЛ-130 · бензиновый V8

[Двигатель ЗИЛ-130](https://retrolib.pdp-11.net/books13/1965_erschov_saletaev.pdf#page=9), 5,97 л, 100 × 95 мм, степень сжатия 6,5. Для холостого хода взяты 500 об/мин из [диапазона 450–500](https://djvu.online/file/i420RqaizW6wC). Верхняя точка соответствует 3200 об/мин.

Угол между рядами 90°, порядок работы 1–5–4–2–6–3–7–8. Цилиндры 1–4 стоят в первом ряду, 5–8 во втором. Для сборки использована структура [пресета V8](../ZJAudio/magnum52.mr). Камера сгорания рассчитана по степени сжатия. Массы, фазы клапанов, длины каналов и характеристики стартера подобраны для симуляции. Две ветви выпуска длиной 121 и 137 дюймов. Под нагрузкой добавлен шум карбюратора, на всех режимах слышна клапанная механика. Прокрутка 0,88 с при 11,2 такта сжатия в секунду, клип 2,1 с.

Технический параметр redline равен 3334 об/мин, поскольку генератор ограничивает сетку 96 % этого значения. Обе ветви используют mild_exhaust_0. Импортёр выравнивает фазы соседних режимов и применяет общий коэффициент усиления ко всем 48 петлям. Запуск берётся из start.wav этого же захвата.

[Банк](../../Assets/Driving/Audio/Zil130/Zil130%20Engine.asset) · [Запуск](../../Assets/Driving/Audio/Zil130/ZIL130Start.wav)

## Повторная генерация

Запусти из корня проекта в PowerShell. Нужны Python с NumPy и [EngineAudioGenerator с запасом по уровню](../ZhiguliAudio/README.md). [Условия использования](../ZhiguliAudio/LICENSE.txt). Генератор записывает служебный файл в runtime, поэтому при общей папке runtime запускай команды последовательно.

```powershell
$tool = (Resolve-Path 'Artifacts/EngineSimulator/ZhiguliCapture/generator').Path
$bank = Join-Path $PWD 'Artifacts/EngineSimulator/Zil130Capture/master'
$preset = Resolve-Path 'Tools/Zil130Audio/zil130.mr'
& "$tool/bin/Release/EngineAudioGenerator.exe" --preset $preset --runtime-root "$tool/ThirdParty/engine-sim-runtime" --entry zil130_v8 --name Zil130 --module-id zil130 --start-crank 0.88 --start-catch .57 --start-settle 4 --sample-rate 48000 --idle-rpm 500 --force-idle-rpm 500 --rpms '500,675,850,1050,1250,1475,1700,1950,2225,2525,2850,3200' --loads '0,0.28,0.62,1' --stabilize 1.4 --capture 3.2 --output $bank
python Tools/ZhiguliAudio/import_bank.py $bank --vehicle Zil130 --impulse "$tool/ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav"
```
