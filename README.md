# Space Battle — первый спринт

[![Покрытие ветки 18 в Codecov](https://codecov.io/gh/ArsniyLaguna/SpaceBattle-OOAIP3/branch/codex%2F18-codecov-coverage/graph/badge.svg)](https://app.codecov.io/gh/ArsniyLaguna/SpaceBattle-OOAIP3)

Учебная игра без графического интерфейса. Автоматический матч 5 на 5 выполняется 120 игровых секунд, выводит реальные события и записывает результат. Первый спринт показывает генерацию игровых команд и этапов матча по `.txt`-шаблонам, макрокоманду и отдельный scope матча.

Текущая ветка `codex/18-codecov-coverage` основана на интеграции работы коллеги, IoC и scope и команды движения. `main` пока содержит стартовую основу; значок выше относится именно к ветке 18.
Значок покажет значение после подключения репозитория к Codecov и первого успешного отчёта GitHub Actions.

## Запуск из корня проекта

Нужен .NET SDK 8.0.401 или совместимый SDK 8 согласно `global.json`.

```sh
dotnet restore SpaceBattle.sln
dotnet run --project src/SpaceBattle.CodeGen -- templates src/SpaceBattle.Game/Generated codegen/actions.json
dotnet build SpaceBattle.sln
dotnet test SpaceBattle.sln --collect:"XPlat Code Coverage" --results-directory TestResults
dotnet run --project src/SpaceBattle.Demo
```

Настройки по умолчанию — [config/match.json](config/match.json). Отдельный файл и путь результата можно задать так:

```sh
dotnet run --project src/SpaceBattle.Demo -- /путь/к/настройкам.json /путь/к/результату.json
```

При обычном запуске итог записывается в `match-result.json`. Игровые секунды выполняются ускоренно; нейросеть, сервер и перенос дампа не реализованы.

## Как устроен первый спринт

1. [Спецификация действий](codegen/actions.json) описывает движение, два поворота, выстрел и вызов припасов; [спецификация этапов](codegen/rules.json) — последовательность игрового такта.
2. Семь [текстовых шаблонов](templates/) описывают адаптеры, команды, регистрации, эффекты, перечисление, отображение и конвейер. Генератор создаёт 18 C#-файлов, используемых матчем.
3. `MacroCommand` выполняет приказы игрового такта; общий IoC создаёт команды через фабрики, используя область `Scope` конкретного матча.
4. Автоматическая стратегия через `IPlayerController` получает снимок матча и возвращает приказ. Это программная граница для будущих контроллеров, а не подключённая нейросеть.
5. Игра выдаёт события, а демонстрационный запуск записывает итог и статистику.

[Динамическое покрытие](docs/18-codecov-coverage.md) · [Композиция движения](docs/17-composable-movement.md) · [IoC и области матчей](docs/16-ioc-and-match-scopes.md) · [Интеграция работы коллеги](docs/15-colleague-generation-integration.md) · [План и сценарий защиты](docs/SPRINT1_PRESENTATION.md) · [Описание архитектуры и SOLID](docs/SOLID_REVIEW.md) · [Тесты и покрытие](docs/COVERAGE.md) · [Правила матча](docs/MATCH_RULES.md) · [Контекст и ограничения](docs/PROJECT_CONTEXT.md)
