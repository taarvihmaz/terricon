# Звуковое оформление WinterCourt

Интеграция использует ORBI_GameAudio_v1.1. В архиве 69 готовых аудиофайлов, четыре документа и 127 идентификаторов исходных записей. Все идентификаторы из манифеста совпали с перечнем авторов и первоисточников в LICENSES.md. Инструментальные записи VCSL и записи сухого и мокрого снега Ивана Габовича опубликованы под CC0. Музыка аранжирована для ORBI. [Versilian Studios](https://versilian-studios.com/vcsl/) · [Сухой снег](https://opengameart.org/content/4-dry-snow-steps) · [Мокрый снег](https://opengameart.org/content/9-wet-snow-steps)

## Исходные файлы

| Папка | Файлы | Объём, байт |
|---|---:|---:|
| Player | 15 | 1 177 150 |
| Projectiles | 7 | 581 232 |
| Enemies | 13 | 1 426 654 |
| Boss | 10 | 2 023 612 |
| Loot | 10 | 1 365 976 |
| UI | 7 | 748 314 |
| Ambient | 2 | 1 833 381 |
| Music | 5 | 5 846 184 |
| Всего | **69** | **15 002 503** |

Файлы находятся в `Assets/WinterCourt/Audio/Clips`. Манифест с настройками, длительностью и SHA-256 каждого файла находится в `Assets/WinterCourt/Audio/Editor/AUDIO_MANIFEST.csv`. Исходный архив проверен по CRC. Все 62 WAV PCM16 mono и 7 OGG Vorbis stereo при 48 кГц полностью декодировались. Дубликатов по SHA-256 файла и декодированных семплов нет. Длительности от 0,120 до 87,273 с, пики от −18,90 до −2,50 dBFS, RMS от −31,06 до −17,92 dBFS. Результаты независимого декодирования в [source_validation.csv](source_validation.csv). SHA-256 архива `711526ca6a0d7117633f4b2ce80280ce09afbc74cc552c6d2a596cf658a659c7`.

Шесть исходных циклов прошли проверку скачка сигнала на стыке и уровня соседних участков. Результаты в [loop_validation.csv](loop_validation.csv). В WebGL Unity перекодирует аудио, поэтому плавность шва исходника и шва в браузере проверяются отдельно. [Unity Manual](https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/webgl/develop/audio)

Аудиосистема сопоставляет 42 идентификатора событий с 47 файлами, включая альтернативные варианты шагов и броска. Три из этих событий ждут запуска меню или механики заморозки. Ещё 22 файла сохранены в проекте для следующих этапов и исключены из банка текущей сборки.

## Orbi и снаряды

| Игровое событие | Файл в Clips | Момент воспроизведения |
|---|---|---|
| Шаг по снегу | `Player/orbi_footstep_snow_01.wav`–`04.wav` | В фазах контакта на кадрах 1 и 9 из 16, в том числе при ходьбе со снежком |
| Начало лепки | `Player/orbi_snowball_prepare.wav` | Вход в Prepare либо Walk Prepare |
| Снежок готов | `Player/orbi_snowball_ready.wav` | Завершение Prepare либо Walk Prepare |
| Бросок | `Player/orbi_snowball_throw_01.wav`–`03.wav` | Создание летящего снаряда |
| Снаряд попал в броню | `Projectiles/snowball_hit_metal.wav` | Столкновение снежка Orbi с противником |
| Снаряд попал в препятствие | `Projectiles/snowball_hit_wall.wav` | Столкновение снежка Orbi с окружением |
| Получение урона | `Player/orbi_damage.wav` | Событие урона, если персонаж выжил |
| Рывок | `Player/orbi_dash.wav` | Вход в Dash |
| Заморозка / оттаивание | `Player/orbi_freeze.wav`, `Player/orbi_unfreeze.wav` | При входе в Freeze и выходе из него. Источник эффекта заморозки ещё предстоит подключить |
| Отключение | `Player/orbi_shutdown.wav` | Смерть Orbi |
| Победный жест | `Player/orbi_victory.wav` | Вход в Victory |

## Противники

| Игровое событие | Файл в Clips | Момент воспроизведения |
|---|---|---|
| Активация щелкунчика | `Enemies/enemy_activation.wav` | Вход в Activate |
| Пробуждение снеговика | `Enemies/snowman_activation.wav` | Вход в Activate у снеговика |
| Лёгкий / тяжёлый шаг | `Enemies/enemy_footstep_light.wav`, `Enemies/enemy_footstep_heavy.wav` | Фаза опоры, тяжёлый звук у гвардейца |
| Движение снеговика | `Enemies/enemy_wheel_movement_loop.wav` | Цикл при движении, прекращается при остановке или уничтожении |
| Замах / прицеливание | `Enemies/enemy_attack_windup.wav` | Состояния PrepareAttack и Aim |
| Лёгкий / тяжёлый удар | `Enemies/enemy_punch.wav`, `Enemies/enemy_heavy_attack.wav` | Сигнал контакта анимации, тяжёлый звук у гвардейца и снеговика |
| Защита | `Enemies/enemy_block.wav` | Событие блока |
| Попадание в броню | `Enemies/enemy_armor_hit.wav` | Получение урона обычным противником |
| Выстрел | `Enemies/enemy_snow_cannon_fire.wav` | Создание снаряда стрелка |
| Перезарядка | `Enemies/enemy_reload.wav` | Событие завершения перезарядки |
| Уничтожение | `Enemies/enemy_destroyed.wav` | Смерть обычного противника |

## Король щелкунчиков

| Игровое событие | Файл в Clips | Момент воспроизведения |
|---|---|---|
| Активация | `Boss/boss_activation.wav` | Начало встречи |
| Тяжёлый шаг | `Boss/boss_footstep_heavy.wav` | Фаза опоры в Walk |
| Предупреждение об ударе | `Boss/boss_attack_windup.wav` | Начало замаха кулаком или подготовки удара о землю |
| Удар кулаком | `Boss/boss_power_punch.wav` | Сигнал контакта Punch |
| Удар о землю | `Boss/boss_ground_slam.wav` | Сигнал контакта GroundSlam |
| Ударная волна | `Boss/boss_shockwave.wav` | Создание волны |
| Заряд дальнего оружия | `Boss/boss_ranged_charge.wav` | Начало подготовки дальнего выстрела |
| Выстрел | `Boss/boss_ranged_attack.wav` | Сигнал выпуска RangedShot |
| Вторая фаза | `Boss/boss_phase_transition.wav` | Вход в PhaseShift |
| Финальное отключение | `Boss/boss_shutdown.wav` | Вход в Death |

## Музыка и атмосфера

| Контекст | Файл в Clips | Воспроизведение |
|---|---|---|
| Меню | `Music/music_main_menu_loop.ogg` | Цикл при входе в сцену MainMenu или Menu. Сцена меню пока отсутствует |
| Обычный бой | `Music/music_combat_loop.ogg` | Цикл при входе в игровую сцену |
| Встреча с боссом | `Music/music_boss_loop.ogg` | Плавная смена боевой музыки при активации босса |
| Победа | `Music/music_victory.ogg` | Однократно при завершении боя с боссом |
| Поражение | `Music/music_defeat.ogg` | Однократно при смерти Orbi |
| Зимний ветер | `Ambient/ambient_winter_wind_loop.ogg` | Цикл в игровых сценах |
| Индустриальный фон | `Ambient/ambient_industrial_hum_loop.ogg` | Дополнительный цикл в FrozenMine |

## Звуки для следующих этапов

| Будущее событие | Файлы в Clips |
|---|---|
| Появление и открытие сундука | `Loot/chest_drop.wav`, `Loot/chest_common_open.wav`, `Loot/chest_rare_open.wav`, `Loot/chest_legendary_open.wav` |
| Подарок, валюта и предметы | `Loot/gift_open.wav`, `Loot/currency_pickup.wav`, `Loot/item_pickup.wav` |
| Улучшение, оплата, механизм и дверь | `Loot/upgrade_received.wav`, `UI/ui_upgrade_purchase.wav`, `Loot/mechanism_activation.wav`, `Loot/door_open.wav` |
| Наведение, выбор, ошибка и начало уровня | `UI/ui_hover.wav`, `UI/ui_click.wav`, `UI/ui_error.wav`, `UI/ui_level_start.wav` |
| Короткие сигналы результатов | `UI/ui_victory.wav`, `UI/ui_defeat.wav` |
| Дополнительные варианты попаданий | `Projectiles/snowball_snow_scatter.wav`, `Projectiles/snowball_ice_burst.wav`, `Projectiles/snowball_electric_discharge.wav`, `Projectiles/snowball_heavy_impact.wav`, `Projectiles/snowball_magnetic_effect.wav` |

В пакете есть звуковой файл для каждого запрошенного класса событий босса. Обычные противники используют общие звуки замаха, попадания в броню и уничтожения. Для будущего меню настроек доступны `GameAudio.GetVolume` и `GameAudio.SetVolume` с группой `AudioBus`.
