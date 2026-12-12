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

## VAZ-2107 collision sounds

The original collision takes in `Assets/Driving/Audio/Resources/VAZ2107Impacts` were made from these CC0 recordings:

- `Freesound_798843_CarBody.mp3` — [car body strikes by harrisonlace](https://freesound.org/people/harrisonlace/sounds/798843/)
- `Freesound_741355_MetalRattle.mp3` — [metal clank by Mish7913](https://freesound.org/people/Mish7913/sounds/741355/)
- `Freesound_816671_MetalCrunch.mp3` — [soda can crush by Sadiquecat](https://freesound.org/people/Sadiquecat/sounds/816671/)

The filenames above refer to the public HQ MP3 previews used to render the bank.
From the project root, run:

```sh
python3 Tools/ZhiguliAudio/build_impacts.py /path/to/freesound-files Assets/Driving/Audio/Resources/VAZ2107Impacts
```

### Тест Car Smash отменён (11 декабря 2026)

После прослушивания в игре прежние шесть CC0-записей Light/Heavy восстановлены
из `AudioSources/CarSmash_Demo/OriginalImpactBank`. Фрагменты демо больше не
используются в активном банке столкновений. Демо и скрипт нарезки сохранены
вне Assets для истории эксперимента.

## ВАЗ-2107. Разбитая фара

Три коротких варианта сделаны из публичных HQ MP3 с лицензией CC0:

- `753899.mp3` — [Lightbulb shattering, LukaCafuka](https://freesound.org/people/LukaCafuka/sounds/753899/)
- `757363.mp3` — [Small flourescent light shattering, LukaCafuka](https://freesound.org/people/LukaCafuka/sounds/757363/)
- `320167.mp3` — [Small shot glass breaking, joshs](https://freesound.org/people/joshs/sounds/320167/)

```sh
python3 Tools/ZhiguliAudio/build_headlights.py /path/to/freesound-files Assets/Driving/Audio/Resources/VAZ2107Impacts/Headlight
```

## ВАЗ-2107. Звуки столкновений и повреждений

Для столбов и фонарей остались исходные Light и Heavy. Car сочетает салонную
и наружную записи столкновения Peugeot 406 с Ford KA. Tree имитирует
короткий удар о ствол с помощью приглушённой салонной записи. Wall добавляет
треск кирпича и используется также для скамеек и неопознанных препятствий.

Все удары, кроме попаданий в столбы и фонари, дополняет слой смятия кузова
CarBody без звона осколков. Для столбов сохранены исходные клипы и громкость.
Hood звучит при новой деформации капота от 5 см за удар. Windshield звучит
один раз при разрушении одного или нескольких окон, громче для лобового.
Headlight срабатывает при разрушении передних фар. У каждого звука три варианта.

Для сборки нужен FFmpeg. Из корня проекта запусти обе команды.

```sh
python3 Tools/ZhiguliAudio/build_material_impacts.py
python3 Tools/ZhiguliAudio/build_vehicle_collision_layers.py
```

Исходники CC0 хранятся в AudioSources. Сведения о записях PauliusI (346299,
346300) есть в RealCarCrash_PauliusI/SOURCES.txt, о записях magnuswaker
(592388) и cejordi84 (232396) в CollisionAuditions_2026-12-11/START_HERE.txt.
Для смятия использован [Sadiquecat, Freesound 816671](https://freesound.org/people/Sadiquecat/sounds/816671/).

## Шаги героя по снегу

`FootstepAudio` автоматически добавляется управляемому герою и использует касания
ног из `SnowFootprints`. Банк `SnowFootsteps/Loose` содержит шесть мягких шагов
OBXJohn (Freesound 416938), `SnowFootsteps/Packed` — шесть шагов по утоптанному
снегу kyles (450838). Оба исходника CC0; ссылки сохранены в
`Assets/Driving/Audio/Resources/SnowFootsteps/LICENSE.txt`.

Толщина слоя учитывает редактирование местности, уборку снега и колею шин.
Слой меньше 6 мм не озвучивается; до 5.5 см используется Packed, выше — Loose.
Сжатая шинами снежная плёнка остаётся Packed. Свежая борозда, которую нога
создаёт до постановки стопы, не меняет характер текущего шага. На асфальте
отдельного звука пока нет — по выбранному пользователем объёму работы.

Варианты не повторяются подряд; бег громче ходьбы. Шаги не запускаются в машине,
при заблокированном управлении, в воздухе или на паузе. Mono PCM 16 bit / 48 kHz,
0.31–0.45 секунды, предварительно загружаются без сжатия.

Пересоздать банк: `python3 Tools/ZhiguliAudio/build_snow_steps.py`. Исходники и
точные таймкоды: `AudioSources/SnowFootsteps_Auditions/game-bank.json`.
