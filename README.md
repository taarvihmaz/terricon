# WinterCourt · этап 9

После сбоя на фабрике игрушек заводной помощник Orbi защищает зимний двор и идёт в замёрзшую шахту за Королём щелкунчиков. Учебный бой знакомит с оружием, выносливостью и мастерской. Враги приносят монеты автоматически. Северные ворота открываются после четырёх волн. За ними - Король щелкунчиков. Сюжет, интерфейс и мастерская доступны на русском, казахском и английском.

| Управление | Действие |
|---|---|
| WASD | Ходьба |
| Shift + WASD | Бег за выносливость |
| Space | Рывок по движению или взгляду |
| Мышь | Прицеливание |
| Левая кнопка мыши, удержание и отпускание | Слепить, зарядить удержанием и выпустить снежок |
| E | Открыть сундук или пройти через открытые ворота |
| Tab | Мастерская |
| Esc | Пауза, закрытие панели или пропуск кат-сцены |

## Запуск и сборка

- **Windows** - распакуйте архив целиком и запустите `WinterCourt.exe`.
- **WebGL** - откройте `index.html` через HTTP. Локальная инструкция находится в `../START_HERE.md`. Файлы `.br` требуют `Content-Encoding: br` и соответствующих MIME-типов `application/wasm`, `application/javascript`, `application/octet-stream`.
- **Unity** - откройте папку проекта в Unity 6000.6.12f1. Стартовая сцена `Assets/WinterCourt/Scenes/MainMenu.unity`. Команды `WinterCourt/Release/Build WebGL` и `WinterCourt/Release/Build Windows x64` используют порядок MainMenu → WinterCourt → FrozenMine. Для сборки нужны соответствующие модули в Hub.
- **Проверки в Editor** - команды `WinterCourt/Testing/Verify tutorial, workshop and restart` и `WinterCourt/Testing/Verify campaign and all upgrades`. Отдельная команда сравнения текстур запускается с выбранной целью WebGL.

## Источники

Новые материалы перечислены в [реестре графики и звука](../Documentation/ASSET_SOURCES.md).

- Сцены, персонажи и базовые боевые механики - проект WinterCourt и набор авторских ассетов `gamee`, предоставленные для разработки.
- Графика меню, HUD и мастерской - предоставленные пакеты [`WinterCourt_GameUI_v2.0_Redesign`](Data/Stage67Documentation/GameUI_v2_README.md) и [`WinterCourt_SkillTree_Redesign_v2`](Data/Stage67Documentation/SkillTree_v2_README.md). Рядом с исходными описаниями лежат манифесты пакетов, включая сведения об авторской графике и генерации. Отдельный текст лицензии на графику в этих двух архивах отсутствует.
- Звуки и музыка - [`ORBI_GameAudio_v1.1`](Data/AudioDocumentation/LICENSES.md). [Таблица звуковых событий этапов 6–7](Data/Stage67Documentation/Feedback_Integration.md).
- Roboto Mono Regular - [Apache License 2.0](Data/Stage67Documentation/RobotoMono-LICENSE.txt).

[Обзор кода](../Documentation/CODE_OVERVIEW.md) · [Проверки локальной версии](../Reports/TEST_RESULTS.md) · [История этапов 6–7](Data/Stage67Documentation/WinterCourt_Stage67_Report.md)
