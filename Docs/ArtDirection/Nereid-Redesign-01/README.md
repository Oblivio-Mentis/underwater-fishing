# NEREID — новая подлодка

**[Посмотреть все 30 игровых ракурсов и сравнения](Gallery.md)** · **[Пройти по кораблю глазами водолаза](Films/01-Walkthrough.mp4)** · **[Открыть PR №19](https://github.com/Oblivio-Mentis/underwater-fishing/pull/19)**

**[Скачать проверенную Windows x64](https://github.com/Oblivio-Mentis/underwater-fishing/releases/download/nereid-redesign-01-review-ee14c7c9/NEREID-Windows-x64.zip)** · **[Посмотреть мантию до и после в игре](ReviewPreview/Mantle-comparison.jpg)**

Распакуйте ZIP и запустите `NEREID/Play-Silent.cmd`. Внешняя мантия Кракена выполнена по одной генерации Tripo. Художник может менять её рельеф в сохранённой сцене Blender и цвет непосредственно в Unity. [Работа с моделью](ArtistGuide.md)

У NEREID теперь два выраженных киля, открытая грузовая стрела и органический нос в силовой обойме. Из центрального зала видно пасть и резервуар. По сторонам сервисного прохода открываются мастерская и разделочный цех. Из раздевалки можно подняться на мостик или пройти через шлюз в океан.

| Для кого | Материал |
|---|---|
| Художник | [Художественные решения](ArtDirection.md), [редактирование в Unity и Blender](ArtistGuide.md), [каталог ассетов](AssetCatalog.csv) |
| Дизайнер уровней | [План обоих этажей](Layout.md), [исходная схема Draw.io](Layout.drawio), [функции, точки доступа и зависимые системы](FunctionParity.csv) |
| Техническая приёмка | [Сетевые сценарии, производительность и ограничения](Validation.md), [проверки по фактическим событиям](Checks.json), [результаты отдельных меток](FrameTimes.csv) |
| Сравнение и сборка | [Исходная и новая сцена по объектам](Before/ShipBindings.csv), [новые привязки](After/ShipBindings.csv), [демонстрация ручных правок](Films/06-Editor.mp4) |

Исходная ревизия [ac2b5c16a0](https://github.com/Oblivio-Mentis/underwater-fishing/commit/ac2b5c16a0c7e8a6ecce89504214a81cd22ff3e0) включает изменения PR [#17](https://github.com/Oblivio-Mentis/underwater-fishing/pull/17) и [#18](https://github.com/Oblivio-Mentis/underwater-fishing/pull/18). Проверяемая ревизия игровых исходников [ee14c7c926](https://github.com/Oblivio-Mentis/underwater-fishing/commit/ee14c7c9265c161d7c24e80408cc791837ef42e2). Последний коммит с материалами доступен в [ветке художественного ревью](https://github.com/Oblivio-Mentis/underwater-fishing/commits/art/raid-nereid-redesign-01). Цель PR — отдельная ссылка на исходную интеграционную ревизию, чтобы в сравнение не попадали предшествующие независимые изменения.
