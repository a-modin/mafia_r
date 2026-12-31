# Jeep Grand Cherokee ZJ Limited 4×4, США, 1996

Серийный пятидверный рестайлинговый ZJ с левым рулём, 5.2 Magnum V8, автоматической коробкой и Quadra-Trac. Кенгурятник выполнен как дополнительное оборудование по заданию. Конструкция и размеры дуг подобраны под бампер и оптику игровой модели.

- [Обзор 1996 года и замеры](https://www.theautochannel.com/vehicles/new/reviews/wk9627.html) подтверждают тип трансмиссии, 220 hp, 3931 lb, P225/70 R16 и разгон 0–60 миль/ч за 8,4 с. Для сравнения [другой тест Car and Driver](https://www.caranddriver.com/reviews/comparison-test/a63498398/1996-acura-ford-jeep-land-rover-nissan-oldsmobile-toyota-suvs-archive-test/) дал 9,1 с.
- [Американская версия в Automobile Catalog](https://www.automobile-catalog.com/car/1996/1320710/jeep_grand_cherokee_limited_4x4_5_2l_v-8_quadra-trac.html) — 5210 см³, 407 Н·м, габариты 4501 × 1760 × 1648 мм, расчётный разгон до 100 км/ч за 8,9 с. [Auto123](https://www.auto123.com/en/new-cars/technical-specs/jeep/grand-cherokee/1996/4wd/limited/) — база и колёса. Колея 1473 мм взята по [ZJ с 5,2 л](https://www.auto-data.net/en/jeep-grand-cherokee-i-zj-5.2i-v8-212hp-4x4-automatic-31370), характеристики европейского двигателя в игру не переносились.
- [Передаточные числа АКПП](https://charm.li/Jeep/1996/Grand%20Cherokee%204WD%20V8-318%205.2L%20VIN%20Y%20MFI/Repair%20and%20Diagnosis/Transmission%20and%20Drivetrain/Automatic%20Transmission%2FTransaxle/Description%20and%20Operation/Gear%20Ratios/). Главная пара 3,73 принята по [каталогу деталей ZJ](https://cdn.xjjeeps.com/pdf/en-us/1994-to-1996-parts-catalog.pdf#page=573).
- [Цвета Grand Cherokee 1996](https://www.automotivetouchup.com/touch-up-paint/jeep/1996/grand-cherokee/) — PJN Moss Green Pearl, PX8 Black, PFA Driftwood Satin Metallic, PW1 Stone White, PG8 Forest Green Pearl. Взята часть палитры модели. Оттенки приближены для игрового шейдера. Порядок задаётся в ZjImport.SetPalette.
- [Фотографии одного Limited 5.2, лот 198491](https://bringatrailer.com/listing/1996-jeep-grand-cherokee-21/). Вид спереди 0, 15–21, сзади 1, 8–12, профиль 2, 7, 13–14, колесо Luxury 22–25, интерьер 3–4, 26, 28–46, багажник 49 и 52, мотор 5 и 55, днище 6 и 58–64. Использованы для сравнения формы. Изображения не входят в игровые ассеты. В описании лота указан Moss Green, на фотографиях машина выглядит существенно светлее. Цвет по умолчанию выбран по названию PJN. Кинематика подвески упрощена игровой моделью четырёх колёс. У серийной машины два неразрезных моста, несмотря на формулировку в объявлении.

## Проверка пропорций

В [швейцарском одобрении типа 1JA802](https://typenscheine.ch/de/Info/1JA802-JEEPGrandCherokee5_2) от 4 октября 1996 года отдельно приведены оба свеса для Grand Cherokee 5.2. Приняты размеры кузова из этого документа. Их сумма с базой даёт ровно 4500 мм. В [американском тесте Car and Driver](https://www.caranddriver.com/reviews/comparison-test/a63498398/1996-acura-ford-jeep-land-rover-nissan-oldsmobile-toyota-suvs-archive-test/) для Limited указаны 177,1 × 70,9 × 64,8 дюйма и база 105,9 дюйма. После перевода в миллиметры это 4498 × 1801 × 1646 и база 2690. Значение ширины 1760 мм из Automobile Catalog не использовано для наружных кромок расширителей.

Для модели высота из швейцарского документа принята по багажнику на крыше, меньшая американская высота сопоставлена с верхом кузова. Точки замера по высоте в этих источниках не уточнены. Для американской версии сохранена [колея 58 дюймов спереди и сзади](https://www.thecarconnection.com/specifications/jeep_grand-cherokee_1996), у швейцарской версии в одобрении типа указаны 1486 и 1492 мм.

| Размер, мм | До | После |
|---|---:|---:|
| Передний свес без дуги | 856 | 810 |
| Колёсная база | 2690 | 2690 |
| Задний свес | 955 | 1000 |
| Длина по бамперам | 4501 | 4500 |
| Ширина по аркам | 1760 | 1800 |
| Высота по крыше | 1649,92 | 1648 |
| Высота по рейлингам с поперечинами | 1714,71 | 1689,71 |
| Колея обеих осей | 1473 | 1473 |
| Радиус шины | 360,7 | 360,7 |

Полный габарит с дугой, зеркалами и багажником на крыше по повторно импортированному FBX составляет 4622 × 2044 × 1690 мм. [Сравнение в Unity](../../Artifacts/ZJ/SideDimensions.png) выполнено с фиксированной ортографической камерой. [Оранжевый контур](../../Artifacts/ZJ/PhotoTrace.png) обведён вручную по снимку из задания. Масштаб и наклон определены по центрам колёс. Из-за перспективы видимые кромки бамперов на фото могут находиться ближе к осям. [Проверка по второму снимку](../../Artifacts/ZJ/body_profile.svg) показывает кузов и стёкла на фоне контура машины из лота Bring a Trailer.
