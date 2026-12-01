# BeatOrbit MVP

Счётчик для Counters+ на Beat Saber 1.44.1. Показывает прошедшее время, процент, кольцо прогресса и радиальные столбики плотности BeatInsight. Пока анализ идёт или плотность недоступна, виден таймер с кольцом.

Для сборки нужны .NET SDK, установка игры с BSIPA, Counters+ и SiraUtil, а также сборка [BeatInsight с Density API v1](https://github.com/Knoot/BeatInsight/blob/main/docs/density-api.md) под 1.44.1. Установленный BeatInsight с той же версией 0.3.1 может не содержать API. Укажите путь к DLL из сборки, в которой он есть.

```powershell
dotnet build -c Release "-p:GameRoot=$env:BEATORBIT_GAME_ROOT" "-p:BeatInsightDll=$env:BEATORBIT_BEATINSIGHT_DLL"
```

Для ручной проверки установите BeatOrbit в `Plugins` вместе с совместимой сборкой BeatInsight и её библиотеками из той же сборки. В настройках Counters+ включите BeatOrbit и выберите позицию HUD. Проверьте обычную и пользовательскую карту, рестарт и старт из середины песни в practice mode. Если виден только таймер, проверьте журнал BSIPA.

Откройте **MODS → BeatOrbit** в главном меню. Настройки сразу меняют превью справа и сохраняются в `UserData/BeatOrbit.json`. Ползунок и три пресета под превью меняют только демонстрационную карту длительностью 4:00.
