# Space Battle

[Архитектура](docs/ARCHITECTURE.md) · [Правила](docs/MATCH_RULES.md) · [План и покрытие](docs/PROJECT_CONTEXT.md) · [История](docs/history/)

Учебная игра без графического интерфейса. Автоматический матч 5 на 5 выполняется 120 игровых секунд, выводит реальные события и записывает результат. Первый спринт показывает генерацию игровых команд и этапов матча по `.txt`-шаблонам, макрокоманду и отдельный scope матча.

## Быстрый старт

Для проверки PR до слияния в main используйте его ветку. В новом каталоге с установленным SDK .NET 8 выполните следующие команды.

```sh
git clone --branch codex/20-engine-boundaries https://github.com/ArsniyLaguna/SpaceBattle-OOAIP3.git
cd SpaceBattle-OOAIP3
dotnet run --project src/SpaceBattle.Demo
```

В конце появятся личные показатели десяти участников и счёт. В GitHub Actions откройте Summary конкретного запуска для просмотра покрытия и артефактов `match` и `coverage-report`. Публикация в Codecov приостановлена.

## Запуск из корня проекта

Нужен .NET SDK 8.0.401 или совместимый SDK 8 согласно `global.json`.

```sh
dotnet restore SpaceBattle.sln
dotnet run --project src/SpaceBattle.CodeGen -- templates src/SpaceBattle.Game/Generated codegen/actions.json
dotnet build SpaceBattle.sln
dotnet test SpaceBattle.sln --collect:"XPlat Code Coverage" --results-directory TestResults
dotnet run --project src/SpaceBattle.Demo
```

Настройки по умолчанию — [config/match.json](config/match.json). Рядом с файлом матча нужны [map.json](config/map.json) с препятствиями и [demo.json](config/demo.json) с параметрами пилота, начальным значением генератора и путём вывода. Для 2×2 поменяйте только `match.teamSize` на 2. Для своей конфигурации скопируйте все три файла в один каталог. В старом формате раздел demo внутри match.json больше не поддерживается.

Запуск со своими путями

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
