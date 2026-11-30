# Space Battle — первый спринт

Учебная игра без графического интерфейса. Автоматический матч 5 на 5 выполняется 120 игровых секунд, выводит реальные события и записывает результат. Первый спринт показывает три `.txt`-шаблона, генерацию игровых команд, макрокоманду и отдельный scope матча.

Актуальная подготовка к первому спринту находится в ветке `codex/14-sprint1-presentation`. Ветки 08–14 последовательно основаны друг на друге; `main` пока содержит стартовую основу.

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

1. [Спецификация действий](codegen/actions.json) задаёт движение и поворот направо.
2. [Три текстовых шаблона](templates/) описывают адаптер, команду и регистрацию. Генератор создаёт из них шесть C#-файлов, которые использует игровой матч.
3. `MacroCommand` выполняет приказы игрового такта; область `Scope` хранит зависимости конкретного матча.
4. Автоматическая стратегия через `IPlayerController` получает снимок матча и возвращает приказ. Это программная граница для будущих контроллеров, а не подключённая нейросеть.
5. Игра выдаёт события, а демонстрационный запуск записывает итог и статистику.

[План и сценарий защиты](docs/SPRINT1_PRESENTATION.md) · [Описание архитектуры и SOLID](docs/SOLID_REVIEW.md) · [Тесты и покрытие](docs/COVERAGE.md) · [Правила матча](docs/MATCH_RULES.md) · [Контекст и ограничения](docs/PROJECT_CONTEXT.md)
