# BeatOrbit — план проекта

BeatOrbit — пользовательский счётчик для CountersPlus. Он показывает время и прогресс песни в круговом HUD и использует BeatInsight как источник плотности объектов выбранной сложности. RadialProgress — рабочее название счётчика.

## Визуальная концепция

В центре — время песни и процент прогресса. Внутреннее кольцо отображает прогресс, внешний график — плотность объектов. Начало песни сверху, движение по часовой стрелке. Голубой цвет — пройденная часть, серый — будущая, оранжевый — пики плотности. Белый указатель отмечает текущую позицию.

Два варианта исходного концепта — Line и Bars. Данные концепта синтетические: песня 4:00, прогресс 37%. SVG из исходного плана пока отсутствуют в рабочей копии.

## Анализ существующих модов

### SongChartVisualizer

[Исходники](https://github.com/NuggoDEV/SongChartVisualizer) · [ChartViewController](https://github.com/NuggoDEV/SongChartVisualizer/blob/master/source/SongChartVisualizer/UI/ViewControllers/ChartViewController.cs)

- `GetNpsSections(IReadonlyBeatmapData)` исключает бомбы, сортирует ноты по времени, группирует их примерно по 25 и рассчитывает NPS.
- `NpsInfo` содержит `Nps`, `FromTime`, `ToTime`.
- `WindowGraph` строит обычный линейный график из отдельных объектов Unity.
- Классы внутренние (`internal`), метод и поле `_npsSections` приватные. Публичного API получения графика не обнаружено.
- Контроллер создаётся только при выполнении условий конфигурации и gameplay.

### CountersPlus

[Исходники](https://github.com/NuggoDEV/CountersPlus) (репозиторий Caeden117 перенаправляет сюда).

- [`BasicCustomCounter`](https://github.com/NuggoDEV/CountersPlus/blob/master/Counters%2B/Counters/Custom/BasicCustomCounter.cs) предоставляет `CounterInit`, `CounterDestroy`, `CanvasUtility`, `Settings`.
- [`CanvasCustomCounter`](https://github.com/NuggoDEV/CountersPlus/blob/master/Counters%2B/Counters/Custom/CanvasCustomCounter.cs) позволяет переподключить существующий Canvas.
- Регистрация стороннего счётчика выполняется через feature `CountersPlus.CustomCounter` в `manifest.json`.
- [`ProgressCounter`](https://github.com/NuggoDEV/CountersPlus/blob/master/Counters%2B/Counters/ProgressCounter.cs) использует `AudioTimeSyncController.songTime`, `songLength` и `Image.FillMethod.Radial360`.

## Архитектура и зависимости

| Компонент | Роль |
|---|---|
| CountersPlus | Регистрация счётчика, размещение и жизненный цикл HUD |
| [BeatInsight](https://github.com/Knoot/BeatInsight) | Источник плотности через публичный Density API v1. При недоступной серии счётчик показывает таймер |
| [SiraUtil](https://github.com/Auros/SiraUtil) | Кандидат для доступа к игровым зависимостям через Zenject. Сначала проверить, какие объекты доступны счётчику через CountersPlus |
| [BeatSaberMarkupLanguage](https://github.com/monkeymanboy/BeatSaberMarkupLanguage) | Кандидат для отдельного экрана настроек, когда появятся параметры отображения |
| [CustomJSONData](https://github.com/Aeroluna/CustomJSONData) | Справочный репозиторий для работы с метаданными карт. BeatOrbit получает готовую серию от BeatInsight, поэтому прямой зависимости для первой версии не требуется |

```mermaid
flowchart TD
    A[BeatmapLevelsModel + gameplay BeatmapKey] --> B[BeatInsight Density API]
    C[AudioTimeSyncController] --> D[RadialProgressCounter]
    B --> D
    D --> E[RadialGraphRenderer + Timer]
    D --> F[CountersPlus HUD / Settings]
```

## Контракт плотности

- Для каждого запуска карты вызвать `BeatInsight.Mod.DensityApi.AnalyzeAsync` с инициализированной игровой моделью `BeatmapLevelsModel`, точным `BeatmapKey` из текущей игровой сцены и токеном отмены. Для результата сверять уровень, характеристику и сложность, а также принадлежность запроса текущему запуску. Сохранить неизменяемый снимок до конца попытки.
- `Available` содержит 90 абсолютных значений в `prepared-objects/s`. Это единица плотности BeatInsight. Значения можно нормализовать по максимуму карты для высоты графика. Нулевая серия из 90 значений — корректная пустая карта.
- Сегмент с индексом `i` занимает интервал от `i × DurationSeconds / 90` до `(i + 1) × DurationSeconds / 90`. Событие на внутренней границе относится к предыдущему сегменту. Нулевое время соответствует первому сегменту, конец песни — последнему.
- Использовать позицию игрового аудио в номинальном времени песни. Ограничить её длительностью серии. Проверить соответствие часов на старте с ненулевой позиции, при смене скорости и перемотке. При недоступной серии или невозможности согласовать часы показывать кольцо и таймер без графика.
- При выходе из сцены, повторном запуске или смене карты отменять запрос и игнорировать запоздавший результат. Отмена может завершиться `OperationCanceledException`. Применять результат и обновлять HUD на потоке Unity. Причину недоступности писать в диагностический лог.

[Документация Density API v1](https://github.com/Knoot/BeatInsight/blob/main/docs/density-api.md)

## Планируемая структура проекта

```text
BeatOrbit/
├── Plugin.cs
├── PluginConfig.cs
├── manifest.json
├── Counters/RadialProgressCounter.cs
├── Rendering/RadialGraphRenderer.cs
├── Services/DensityTimelineProvider.cs
└── UI/
    ├── SettingsController.cs
    └── Settings.bsml
```

## Радиальные координаты

Угол равен `2π × t / T`, где `t` и `T` заданы в одном времени песни. Для внешнего графика радиус равен `R + H × density / maxDensity`. Если максимум равен нулю, высота графика равна нулю. Bars занимает угловой интервал сегмента, Line соединяет значения в центрах сегментов без соединения конца песни с началом.

## Отрисовка и жизненный цикл

- В `CounterInit()` показать таймер и запустить анализ. Построить геометрию графика после получения снимка.
- Реализовать собственный Unity UI `Graphic` с `OnPopulateMesh(VertexHelper vh)` вместо сотен GameObject.
- В `Tick()` обновлять время, кольцо и указатель. Для подсветки пройденного графика можно использовать материал с параметром прогресса или отдельный динамический слой.
- В `CounterDestroy()` отменить запрос, удалить созданные UI-объекты и освободить ресурсы.
- Обработать пустую серию, нулевую длительность, перемотку в practice mode, отсутствие HUD и повторный запуск.

## Настройки

| Настройка | Варианты |
|---|---|
| Graph Style | Line / Bars / Filled |
| Graph Direction | Outward / Inward |
| Timer Mode | Elapsed / Remaining / Percent |
| Graph Height | Высота пиков |
| Ring Radius | Радиус кольца |
| Graph Resolution | Детализация геометрии. Исходная серия BeatInsight всегда содержит 90 сегментов |
| Highlight Passed | Подсветка пройденного |
| Peak Highlight | Подсветка пиков |
| Current Position | Указатель |
| Graph Opacity | Прозрачность |

## Совместимость и лицензии

Целевая версия — Beat Saber 1.44.1 с CountersPlus 2.3.12. Для интеграции нужна сборка BeatInsight под 1.44.1 с Density API v1 и её сопутствующими библиотеками. Некоторые сборки BeatInsight 0.3.1 выпущены до добавления API. Совместимость BeatOrbit с BS 1.40.8 пока не заявлена.

- [CountersPlus — MIT](https://github.com/NuggoDEV/CountersPlus/blob/master/LICENSE).
- [SongChartVisualizer — GPL-3.0](https://github.com/NuggoDEV/SongChartVisualizer/blob/master/LICENSE). При заимствовании кода соблюдать условия GPL-3.0, включая требования к распространению исходников производной работы.

## Порядок реализации и проверки

1. Подготовить сборку BeatInsight под BS 1.44.1 с Density API v1. Зафиксировать ревизию и проверить, что в DLL есть `AnalyzeAsync`.
2. Проверить в игре регистрацию Custom Counter, доступ к `AudioTimeSyncController`, получение точного игрового `BeatmapKey` и доступ к `BeatmapLevelsModel`. Показать время и кольцо в позиции, заданной CountersPlus.
3. Подключить снимок BeatInsight и первый стиль графика Bars. Проверить встроенную и пользовательскую карту, две сложности одной песни, пустую и недоступную серии. На недоступной серии таймер должен продолжать работать.
4. Проверить паузу, запуск с ненулевой позиции, изменение скорости, перемотку назад, быстрый рестарт и смену карты во время запроса. Указатель должен следовать за игровыми часами, а результат предыдущего запроса не должен появляться в новом HUD.
5. После проверки в игре добавить Line, Filled и настройки из таблицы. Уточнить размеры и цвета по виду HUD в шлеме.
