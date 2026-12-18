# Проверка сборки

[Запуск](../README.md) · [Архитектура](ARCHITECTURE.md) · [Правила](MATCH_RULES.md) · [GitHub Actions](https://github.com/ArsniyLaguna/SpaceBattle-OOAIP3/actions/workflows/ci.yml)

## Автоматические проверки

В локальном прогоне прошли 187 тестов. Демо с исходными настройками завершилось со счётом 26–27 в пользу B. В CI каждое выполнение заново генерирует исходники, проверяет их совпадение с Git, запускает тесты и демо. В Summary опубликовано покрытие для конкретного коммита, в артефактах доступны match и coverage-report.

| Сборка | Строки | Ветви |
|---|---:|---:|
| CodeGen | 92,53% | 81,15% |
| Configuration | 96,42% | 80,00% |
| Demo | 98,75% | 87,20% |
| Engine | 100,00% | 93,47% |
| Game | 99,12% | 85,24% |
| Server | 94,35% | 76,51% |

Воспроизвести измерение из корня проекта можно командой

~~~sh
dotnet test SpaceBattle.sln --collect:"XPlat Code Coverage" --results-directory TestResults
~~~

## Что проверяют тесты

- [Расширение генерации](../tests/SpaceBattle.Tests/CodegenExpansionTests.cs), [макрокоманды](../tests/SpaceBattle.Tests/MacroCommandTests.cs) и [области IoC](../tests/SpaceBattle.Tests/IocIntegrationTests.cs).
- [Правила матча](../tests/SpaceBattle.Tests/BattleMatchTests.cs), [столкновения торпед](../tests/SpaceBattle.Tests/ProjectileRegressionTests.cs) и [автономное выполнение](../tests/SpaceBattle.Tests/DemoIntegrationTests.cs).
- [Сетевой вход и изоляция матчей](../tests/SpaceBattle.Tests/ServerTests.cs), [сбой хранения](../tests/SpaceBattle.Tests/ServerStorageTests.cs) и [перенос подтверждённых действий](../tests/SpaceBattle.Tests/HandoffTests.cs). Для имитации аварии тест копирует файлы работающего сервера до его штатной остановки.

## Отдельная проверка двумя процессами

На одном компьютере с общим каталогом проведены два эксперимента. В каждом работали пять матчей 2×2 с двадцатью WebSocket-клиентами. После приёма двадцати команд поворота основной процесс остановили между тактами. В первом опыте использовали SIGINT, во втором SIGKILL.

В обоих опытах резерв восстановил состояния всех пяти игр. Повторные запросы на тот же такт получили отказ. После паузы каждый корабль повернулся один раз. Для двух физических компьютеров остаётся проверить сетевую блокировку и поведение диска при отключении узла. [Порядок запуска](ARCHITECTURE.md#восстановление)
