# Audi 80 B3 1.8 S Kat. · 1990

[Локальный отчёт](../../Artifacts/Audi80/README.md) · [Blender](../../Artifacts/Audi80/Audi80.blend) · [Игровая модель](../../Assets/Driving/Models/Audi80/Audi80.fbx) · [Префаб](../../Assets/Driving/Models/Audi80/Audi80%20Parked.prefab)

В каталоге Artifacts проект сохраняет в Git только файлы Blender. Кадры, журналы, замеры и отчёт остаются в рабочей папке. В свежей копии репозитория для повторного импорта из готовых узлов используй существующий атлас из Assets и запусти команду экспорта, чтобы создать материалы и данные для снега.

Леворульный немецкий седан Typ 89 с мотором PM, катализатором, передним приводом, пятиступенчатой механической коробкой и колёсами 175/70 R14. Для Москвы 1996 года выбран подержанный автомобиль со штатными колпаками, тёмным пластиком, овальной наклейкой D, московскими номерами 77-го региона и небольшим слоем пыли. Это художественный выбор. Статистика парка по моделям в Москве за 1996 год не использовалась.

Для двигателя и запуска используется [собственный банк PM](../Audi80Audio/README.md).

## Основания для модели

- [ADAC, Audi 80 1.8 S Kat.](https://www.adac.de/rund-ums-fahrzeug/autokatalog/marken-modelle/audi/80/b3/253710/) даёт период выпуска, массу 1 030 кг, мотор, размеры, шины и динамику. Для длины приняты 4 393 мм. [Сведения по Typ 89](https://audi80.ru/Techinfo/Outer/) использованы для колеи 1 411 / 1 430 мм и просвета 120 мм.
- [Руководство So wird’s gemacht, том 59, с. 13](https://api.pageplace.de/preview/DT0400.9783768884426_A28846596/preview-9783768884426_A28846596.pdf#page=13) подтверждает Mono-Jetronic и 66 кВт при 5 500 об/мин для PM. У руководства пик момента 142 Н·м при 3 250 об/мин, у ADAC при 3 350. В игре взяты обороты ADAC. [Таблица коробок B3](https://audi80.ru/Techinfo/B3TransmissionCodes/) использована для подбора ряда AKL. Это предположение для выбранного экземпляра.
- [Фирменный буклет Audi 80 для Нидерландов](https://autocatalogarchive.com/wp-content/uploads/2023/03/Audi-80-1986-NL-1-1.pdf) использован для формы раннего европейского B3. Развороты с кузовом и салоном лежат в [References/Audi80](../../References/Audi80/). [Профиль на с. 32–33](../../References/Audi80/profile.jpg) снят с перспективой. Точного чертежа этой комплектации нет. Углы, границы проёмов и свесы оценены по снимкам и увязаны с габаритами. [Таблица](../../Artifacts/Audi80/profile.md) разделяет эти оценки и паспортные размеры.
- Для сверки внешности использованы фотографии 1.8 S 1990 года [на Wikimedia Commons](https://commons.wikimedia.org/wiki/File:1990_Audi_80_1.8_S_(B3)_(16122909134).jpg) и [другой ракурс](https://commons.wikimedia.org/wiki/File:Audi_80_1.8_S_1990_(9518741715).jpg). [Галерея NetClassic](https://www.netclassic.it/modello/81962bd256b255ef102805d36aab461652479180) показывает размещение узлов и отделку багажника B3 с двигателем NE. Оборудование ГБО этого экземпляра исключено. Конфигурация впуска PM и разводка под капотом приближённые.
- [Каталог цветов 1990 года](https://oemwolf.com/wiki/audi/local_market/audi_80_90_avant/1990/color_combinations.html) послужил ориентиром для LZ3Z Cayenne, LY9Z Panthero, L90E Alpinweiss и LY1Z Bambus. Оттенки переданы приближённо для освещения игры. У стартового бордового покрытия снижены блеск и насыщенность.

## Повторная подготовка

1. Рабочие файлы лежат в [Artifacts/Audi80](../../Artifacts/Audi80/). У собранного файла и отдельных узлов разные назначения. Сценарий сборки берёт узлы из `body.blend`, `gear.blend`, `exterior.blend`, `cabin.blend`, `bays.blend` и перезаписывает `Audi80.blend`. При ручной правке сохрани изменённые узлы до повторной генерации. Blender 4.4.1 работает в метрах. Ось X направлена влево, −Y вперёд, Z вверх. Начало координат на земле в середине базы. [layout.py](layout.py) задаёт общие оси и опорные точки, [surfaces.py](surfaces.py) задаёт поверхности.
2. Для полной регенерации из корня проекта запусти следующие команды. В Python нужны Pillow и шрифт Arial Bold по пути из [cabin_dials.py](cabin_dials.py). Для повторного экспорта существующих файлов достаточно последней команды Blender и копирования атласа.

   ```sh
   python3 Tools/Audi80/cabin_dials.py
   for part in layout body gear exterior cabin bays body_review cabin_check cabin_solids bays_check exterior_review cabin_review
   do
       blender --background --factory-startup --python-exit-code 1 --python "Tools/Audi80/$part.py" || exit 1
   done
   blender --background --factory-startup --python-exit-code 1 --python Tools/Audi80/assembly.py -- --export
   cp Artifacts/Audi80/Audi80Dials.png Assets/Driving/Models/Audi80/
   ```

3. [assembly.py](assembly.py) создаёт щётки, иерархию, FBX, описание материалов, данные для снега и измерения до и после повторного импорта FBX. В отдельной копии проекта с закрытым редактором скопируй [Audi80Import.cs](Audi80Import.cs) и [Audi80Weather.cs](Audi80Weather.cs) в `Assets/Driving/Editor`. Запусти Unity 6000.3.29f1 с аргументами `-batchmode -projectPath "$PWD" -executeMethod Audi80Import.Build -quit`. Сохрани имеющиеся .meta. У префаба обновятся ссылки, клип щёток, карта контакта и снег. Сборщик обновляет общий каталог LOD, поэтому сравни изменения остальных моделей перед переносом. Для этой поставки перенесены только ссылки Audi.
4. [register.py](register.py) добавляет отсутствующие ссылки в исходные сцены проекта по соседней записи Jeep. В поставленных сценах Audi уже есть. Команда `python3 Tools/Audi80/profile.py` заново строит таблицу и наложение по трём файлам с координатами вершин.
5. Основные тесты [Audi80Tests.cs](../../Assets/Driving/Tests/Editor/Audi80Tests.cs) доступны в Unity Test Runner. Для снимков, сравнения и записи звука в тестовой копии дополнительно положи [Audi80Preview.cs](Audi80Preview.cs) и [Audi80Listen.cs](Audi80Listen.cs) в `Assets/Driving/Tests/Editor`. Запускай с графикой и звуком, фильтр `-runTests -testPlatform EditMode -testFilter 'Audi80Tests;Audi80Preview;Audi80Listen' -testResults Artifacts/Audi80/check.xml -logFile Artifacts/Audi80/check.log`. Вывод `python3 Tools/Audi80/budget.py Artifacts/Audi80/check.log` даёт разбивку треугольников по узлам. Для миниатюры используется GameIcon.png, уменьшенная до 432 × 288.
