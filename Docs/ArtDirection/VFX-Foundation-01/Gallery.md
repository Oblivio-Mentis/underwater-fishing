# Рыбалка в игре

Кадры сняты локальной камерой водолаза в сетевой игровой локации. Полные PNG сохраняют HUD и обычное разрешение 1920 × 1080. Состояние и координаты камеры для каждого дубля записаны в [журнале съёмки](Checks/Capture.json). Сборки, время и автора выстрела или захвата можно проверить по [сетевым событиям](Checks/Network.json).

| | Событие | До | После | Запись движения |
|---|---|---|---|---|
| F01 | Иглорыба в спокойной фазе | [PNG](Before/F01.png) | [PNG](After/F01.png) | [Четыре вида](Films/After-Cruise.mp4) |
| F02 | Фонарная рыба осматривает риф | [PNG](Before/F02.png) | [PNG](After/F02.png) | [Плавание](Films/After-Cruise.mp4) |
| F03 | Щетинник на проходе | [PNG](Before/F03.png) | [PNG](After/F03.png) | [Плавание](Films/After-Cruise.mp4) |
| F04 | Скат в толще воды | [PNG](Before/F04.png) | [PNG](After/F04.png) | [Плавание](Films/After-Cruise.mp4) |
| F05 | Принятый выстрел гарпуна | [PNG](Before/F05.png) | [PNG](After/F05.png) | [Выстрел и реакция](Films/After-Bristlefish.mp4) |
| F06 | Зацеп, удар и трос на теле | [PNG](Before/F06.png) | [PNG](After/F06.png) · [после события Impact](After/F06-contact.png) | [Выстрел и реакция](Films/After-Bristlefish.mp4) |
| F07 | Сопротивление мелкой рыбы | [PNG](Before/F07.png) | [PNG](After/F07.png) | [Иглорыба](Films/After-Needlefish.mp4) |
| F08 | Тяжёлая рыба пытается уйти | [PNG](Before/F08.png) | [PNG](After/F08.png) | [Щетинник](Films/After-Bristlefish.mp4) |
| F09 | Подготовка рывка у дна | [PNG](Before/F09.png) | [PNG](After/F09.png) | [Борьба у грунта](Films/After-Bottom.mp4) |
| F10 | Импульс тела и хвоста | [PNG](Before/F10.png) | [PNG](After/F10.png) | [Реальная скорость](Films/After-Bottom.mp4) · [×0,5](Films/After-Bottom-half-speed.mp4) |
| F11 | Сопротивление ослабевает | [PNG](Before/F11.png) | [PNG](After/F11.png) | [Два гарпуна](Films/After-Coop.mp4) |
| F12 | Пойманная иглорыба в выбранном слоте | [PNG](Before/F12.png) | [иглорыба](After/F12.png) · [фонарная рыба](After/F12-lanternfish.png) | [Поимка, выбор слота и клетка](Films/After-Hand-and-cage.mp4) |
| F13 | Обрыв под нагрузкой | [PNG](Before/F13.png) | [PNG](After/F13.png) | [Обрыв и возврат камеры](Films/After-Break.mp4) |
| F14 | Два игрока цепляют одного щетинника | [PNG](Before/F14.png) | [рыбак](After/F14.png) · [напарник](After/F14-other-eye.png) | [рыбак](Films/After-Coop.mp4) · [напарник](Films/After-Coop-helper.mp4) |
| F15 | Страховка руками | [PNG](Before/F15.png) | [напарник](After/F15.png) · [рыбак](After/F15-other-eye.png) | [напарник](Films/After-Rescue-helper.mp4) · [рыбак](Films/After-Rescue.mp4) |
| F16 | Борьба рядом с грунтом | [PNG](Before/F16.png) | [PNG](After/F16.png) | [У дна](Films/After-Bottom.mp4) |
| F17 | Борьба в открытой воде | [PNG](Before/F17.png) | [PNG](After/F17.png) | [На фоне рифа](Films/After-Bristlefish.mp4) |
| F18 | Передача живой рыбы в клетку штатной кнопкой | [PNG](Before/F18.png) | [PNG](After/F18.png) | [Передача улова](Films/After-Hand-and-cage.mp4) |
| F19 | Живой улов в резервуаре | [PNG](Before/F19.png) | [рыба 811011](After/F19.png) · [крупный фрагмент](ReviewPreview/F19-stock-detail.jpg) · [общий план](After/F19-context.png) | [Изменение точки наблюдения](Films/After-Reservoir-stock.mp4) |
| F20 | Взрыв и разлёт улова | [PNG](Before/F20.png) | [взрыв](After/F20.png) · [разлёт](After/F20-dispersal.png) | [исходная сборка](Films/Before-Blast.mp4) · [новая сборка](Films/After-Blast.mp4) |

В F12 карман и модель в руках используют один CargoId. В штатном виде от первого лица тонкое тело иглорыбы частично закрывают перчатки. Дополнительная фотография показывает более широкий профиль фонарной рыбы. Для F19 сохранён исходный кадр с игровой камеры. Деталь воспроизводит прямоугольник 490 × 270 пикселей вокруг загруженной рыбы 811011.

### Сравнение движения

Обе камеры принадлежат игровым сетевым владельцам. Сценарий задаёт начальную станцию, вид рыбы и действия игрока. Дальше ход борьбы определяет сервер. Проходы записаны отдельно, поэтому моменты поворотов и случайно проплывающие соседи различаются. В чистом варианте выключены визуальные выбросы и шлейфы, сохраняются движения тела, поведение рыбы, мир и снасть. Видео сохраняет интервалы игровой записи при скорости симуляции 1. Частота записи каждого клипа и самый длинный разрыв приведены в [паспорте видео](Checks/Films.json).

| Вид или действие | Чистое движение | С эффектами | Исходная версия |
|---|---|---|---|
| Спокойное плавание всех четырёх видов | [Чисто](Films/Clean-Cruise.mp4) | [Эффекты](Films/After-Cruise.mp4) | [До](Films/Before-Cruise.mp4) |
| Иглорыба на гарпуне | [Чисто](Films/Clean-Needlefish.mp4) | [Эффекты](Films/After-Needlefish.mp4) | [До](Films/Before-Needlefish.mp4) |
| Фонарная рыба на гарпуне | [Чисто](Films/Clean-Lanternfish.mp4) | [Эффекты](Films/After-Lanternfish.mp4) | |
| Щетинник на гарпуне | [Чисто](Films/Clean-Bristlefish.mp4) | [Эффекты](Films/After-Bristlefish.mp4) | [До](Films/Before-Bristlefish.mp4) |
| Скат с двумя рыбаками | [Чисто](Films/Clean-Sailray.mp4) | [Эффекты](Films/After-Sailray.mp4) | |

Ближние виды в свободном движении показывают [иглорыбу](After/F01-detail.png), [фонарную рыбу](After/F02-detail.png), [щетинника](After/F03-detail.png) и [ската](After/F04-detail.png). При сближении с водолазом рыба может перейти от спокойного хода к уходу. Исходные спокойные состояния относятся к F01–F04 в таблице.

Сравнительные листы новой версии охватывают [F01–F04](ReviewPreview/After-F01-F04.jpg), [F05–F08](ReviewPreview/After-F05-F08.jpg), [F09–F12](ReviewPreview/After-F09-F12.jpg), [F13–F16](ReviewPreview/After-F13-F16.jpg) и [F17–F20](ReviewPreview/After-F17-F20.jpg).
