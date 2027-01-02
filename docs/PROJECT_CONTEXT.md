# Проверка Space Battle · 2 января 2027

[Запуск](../README.md) · [Инструкция игрока](USER_GUIDE.md) · [Демонстрация](DEMO.md) · [API](AGENT_API.md) · [Нагрузка](PERFORMANCE.md) · [GitHub Actions](https://github.com/ArsniyLaguna/SpaceBattle-OOAIP3/actions/workflows/ci.yml)

Проверены исходники [`bc47300`](https://github.com/ArsniyLaguna/SpaceBattle-OOAIP3/commit/bc4730029d39060cd4f891d574b6bbd14d3d0c64) из ветки `codex/28-preweb-reliability`. Прогон выполнен на macOS arm64 с .NET SDK 8.0.401 в отдельной копии без `bin`, `obj` и рабочих данных сервера. Пакеты NuGet были доступны локально.

## Результаты

| Проверка | Что получилось |
|---|---|
| Сборка Release | 0 ошибок, 0 предупреждений |
| Автоматические тесты | 311 из 311 прошли, пропусков нет |
| Генерация | Все 18 файлов C# из нового каталога побайтно совпали с файлами в репозитории |
| Автономный матч 5×5 | 120 игровых секунд, победа A со счётом 24–17, результат записан в `match-result.json` |
| Сетевой матч 2×2 через Verify | За 15 игровых секунд принято 300 из 300 приказов, p95 ответа 183,13 мс. Все четыре клиента повторно получили итог. `Pass=true` |
| Браузер | Четыре независимых сеанса Chromium. Повтор параметра DSL отклонён. В комнате на 12 секунд проверены ход с клавиатуры, возврат после обновления вкладки, журнал и финал. Все увидели счёт 1–0 и рейтинг своей команды, 1015 либо 985 |
| Перенос пяти матчей 2×2 | При штатной и аварийной остановках по 20 подтверждённых приказов, 20 отклонённых повторов и 20 квитанций |

В сетевом матче клиенты прочитали 296 квитанций. После завершения сессии финальная квитанция каждого игрока отдельно недоступна. Принятый приказ может привести к игровому отказу, например при нехватке топлива. [Как читать ответ сервера](AGENT_API.md#подтверждение-и-результат).

## Как повторить

Из корня проекта в новой копии выполните команды ниже. Для сравнения генерации нужен пустой временный каталог.

```sh
dotnet restore SpaceBattle.sln -m:1
dotnet build SpaceBattle.sln -c Release --no-restore -m:1
dotnet test SpaceBattle.sln -c Release --no-build -m:1 --collect:"XPlat Code Coverage" --results-directory TestResults
generated=$(mktemp -d)
dotnet run -c Release --no-build --project src/SpaceBattle.CodeGen -- templates "$generated" codegen/actions.json
diff -qr src/SpaceBattle.Game/Generated "$generated"
dotnet run -c Release --no-build --project src/SpaceBattle.Demo
```

Пустой вывод `diff` означает совпадение файлов. Для сетевой проверки запустите сервер и Verify по [сценарию демонстрации](DEMO.md). В январском прогоне NuGet Audit был отключён при восстановлении зависимостей. Запуск GitHub Actions проверяйте отдельно для нужного коммита.

## Покрытие тестами

Отчёт Cobertura для Release показывает 92,44% строк и 77,76% ветвей. Показатели относятся к сборкам из таблицы. В них не входит код браузера и работа отдельных процессов в сетевых экспериментах.

| Сборка | Строки | Ветви |
|---|---:|---:|
| Verify | 90,72% | 64,28% |
| Client | 46,96% | 41,56% |
| SpaceBattle.Engine | 100,00% | 93,75% |
| SpaceBattle.Server | 93,16% | 83,92% |
| SpaceBattle.Demo | 98,50% | 91,93% |
| SpaceBattle.Configuration | 96,15% | 70,00% |
| SpaceBattle.CodeGen | 98,07% | 87,50% |
| SpaceBattle.Game | 100,00% | 82,53% |

## Что проверяют тесты

- [Настройки комнаты](../tests/SpaceBattle.Tests/RoomDslTests.cs), [журнал событий](../tests/SpaceBattle.Tests/EventLogTests.cs), [удары метеоритов](../tests/SpaceBattle.Tests/MeteorImpactTests.cs) и [координаты гибели](../tests/SpaceBattle.Tests/DeathPositionTests.cs).
- [Повторная сверка профилей](../tests/SpaceBattle.Tests/UserRecheckTests.cs) после временной недоступности одной из копий базы.
- [Расширение генерации](../tests/SpaceBattle.Tests/CodegenExpansionTests.cs), [макрокоманды](../tests/SpaceBattle.Tests/MacroCommandTests.cs) и [области IoC](../tests/SpaceBattle.Tests/IocIntegrationTests.cs).
- [Правила матча](../tests/SpaceBattle.Tests/BattleMatchTests.cs), [столкновения торпед](../tests/SpaceBattle.Tests/ProjectileRegressionTests.cs) и [автономное выполнение](../tests/SpaceBattle.Tests/DemoIntegrationTests.cs).
- [Сетевой вход и изоляция матчей](../tests/SpaceBattle.Tests/ServerTests.cs), [сбой хранения](../tests/SpaceBattle.Tests/ServerStorageTests.cs) и [перенос подтверждённых действий](../tests/SpaceBattle.Tests/HandoffTests.cs). Для имитации аварии тест копирует файлы работающего сервера до его штатной остановки.

## Границы проверки переноса

На одном Mac основной и резервный процессы использовали общий локальный каталог. Перед каждой проверкой резерв ждал освобождения `writer.lock`. После подтверждения 20 поворотов основной процесс завершили штатно через SIGINT, затем повторили опыт с новым каталогом и SIGKILL. [Клиент проверки](../tools/Handoff/Program.cs) подключался к резерву, повторял приказы и сверял идентификаторы игр, такт, действие и отсутствие отказа в квитанции. Проверка заканчивалась после получения квитанций.

Отдельные компьютеры и сетевой диск ещё не проверены. При потере питания или сбое общего диска возможна потеря последних записей. [Условия восстановления](ARCHITECTURE.md#восстановление) · [Проверка на трёх компьютерах](../tools/Handoff/README.md).

## Предыдущие этапы

[Декабрьский план](PRE_WEB_PLAN.md) и [отчёт до появления веб-клиента](PRE_WEB_REPORT.md) описывают более ранние версии. Их результаты относятся к указанным там сборкам.
