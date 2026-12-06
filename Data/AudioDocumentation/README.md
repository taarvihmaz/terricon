# ORBI - Game Audio v1.1

69 готовых аудиоассетов для Christmas Industrial Retro-Futurism: снежная игрушечная фабрика, заводной Orbi, деревянно-металлические щелкунчики и индустриальный босс. Версия 1.1 использует CC0-записи реальных инструментов и снега, оригинальные аранжировки и тихие синтетические слои для механики. Источники и преобразования перечислены в LICENSES.md и колонках Source / Source IDs манифеста.

В v1.1 переписаны пять музыкальных композиций: фортепиано, арфа, глокеншпиль, маримба, вибрафон, блокфлейта и записанная перкуссия; добавлены сдержанные бубенцы, паузы и динамика фраз. В эффектах прежние ведущие резонаторы заменены записями снега, дерева, трещоток и металлических ударов. Сохранены имена файлов, папки и игровые события. Старый архив v1.0 сохранён отдельно; актуальный - ORBI_GameAudio_v1.1.zip.

## Содержимое

| Папка | Файлов | Назначение |
|---|---:|---|
| Player | 15 | Orbi: движение, атака, состояния |
| Projectiles | 7 | Снег, лёд, электричество, магнит |
| Enemies | 13 | Пехотинец, гвардеец, стрелок, снеговик |
| Boss | 10 | Король щелкунчиков |
| Loot | 10 | Сундуки, подарки, предметы, механизмы |
| UI | 7 | Интерфейс и результаты уровня |
| Ambient | 2 | Зимний ветер, заводской фон |
| Music | 5 | Меню, бой, босс, победа, поражение |

WAV: PCM16 / mono / 48 kHz. OGG: Vorbis / stereo / 48 kHz, nominal 176 kbps (managed 160–192 kbps). Точные длительности, пики, громкости и игровые события для каждого файла находятся в `AUDIO_MANIFEST.csv`. Измерения выполнены после экспорта; см. `QA_REPORT.md`.

## Быстрый импорт

1. Скопируйте всю папку `GameAudio` в `Assets/Audio/ORBI/`. Документация может остаться рядом с аудио.
2. Создайте AudioMixer `ORBI_Mixer` с группами `Music`, `SFX`, `UI`, `Ambient` под Master.
3. Назначьте каждому AudioSource нужную Output Group, отключите Play On Awake у событийных звуков.
4. Начните с громкостей из манифеста. Это линейный `AudioSource.volume` (0–1), а не dB.
5. В сцене должен быть один активный AudioListener. Проверьте все циклы и несколько одновременных попаданий на целевой платформе.

Доступа к основному проекту нет: все значения ниже - рекомендуемая отправная точка, а не проверенная конфигурация конкретной игры.

## Audio Import Settings

| Тип | Load Type | Compression Format | Прочее |
|---|---|---|---|
| Короткие Player / UI / Loot / попадания | Decompress On Load | PCM; при ограничении памяти попробовать ADPCM | Preserve Sample Rate; Preload Audio Data включён |
| Длинные boss shutdown/activation | Decompress On Load; оценить память в Profiler | PCM или ADPCM после сравнения на слух | 48 kHz; Force To Mono не нужен - WAV уже mono |
| Music | Streaming | Vorbis, Quality около 80–100 как старт | Force To Mono выключен; Preserve Sample Rate |
| Ambient | Streaming | Vorbis | Stereo; Preserve Sample Rate |
| enemy_wheel_movement_loop | Decompress On Load | PCM | Mono; непрерывный отдельный AudioSource |

Unity перекодирует исходники под платформу: итоговое качество и размер сборки зависят от Import Settings. Не включайте Normalize при принудительном mono-downmix: пакет уже имеет намеренный баланс громкости. Названия настроек и платформенные ограничения уточняйте для установленной версии Editor. [Официальная справка AudioClip](https://docs.unity3d.com/6000.0/Documentation/Manual/class-AudioClip.html).

## AudioSource и пространственное звучание

Для `UI`, `Music` и фоновой `Ambient` используйте Spatial Blend = 0 (2D), Stereo Pan = 0, Doppler Level = 0. Pitch музыки и циклов всегда 1.00. Музыку удобно держать на persistent объекте с защитой от создания второго экземпляра при загрузке сцен.

В top-down игре шаги и атаки можно начать с Spatial Blend = 0. Если нужно позиционирование, используйте 3D или смешанный режим и AudioListener на следящем за игроком объекте. Для начала: Min Distance 2, Max Distance 18 игровых единиц, Linear Rolloff; масштаб сцены потребует настройки. В XY-игре учтите расстояние по Z между Listener и источниками. Звуки босса: Max Distance ориентировочно 25–30. [Справка AudioSource](https://docs.unity3d.com/6000.0/Documentation/Manual/class-AudioSource.html).

Используйте небольшой пул AudioSource для одновременных эффектов. Pitch относится ко всему AudioSource, поэтому не меняйте его на источнике, где ещё звучит другой эффект. Для шагов ниже используется один источник с заменой предыдущего шага; если нужен overlap, выделяйте свободный источник из пула. Ограничьте число повторяющихся попаданий и валютных звуков, например 3–4 одновременных экземпляра и интервал не меньше 40–70 ms. Это игровые настройки, не ограничения аудиофайлов.

## Шаги без повторения подряд

Поместите код в `OrbiFootsteps.cs`, назначьте четыре WAV и отдельный AudioSource в Inspector. Вызовите `Step()` через Animation Event в момент контакта ноги. Пример не требует сторонних пакетов; компиляция в вашем проекте ещё не проверена.

```csharp
using UnityEngine;

public sealed class OrbiFootsteps : MonoBehaviour
{
    [SerializeField] private AudioSource source;
    [SerializeField] private AudioClip[] snowSteps;
    private int last = -1;

    public void Step()
    {
        if (source == null || snowSteps == null || snowSteps.Length == 0)
            return;

        int index = Random.Range(0, snowSteps.Length);
        if (snowSteps.Length > 1 && index == last)
            index = (index + Random.Range(1, snowSteps.Length)) % snowSteps.Length;

        last = index;
        source.Stop();
        source.loop = false;
        source.pitch = Random.Range(0.94f, 1.06f);
        source.volume = Random.Range(0.60f, 0.68f);
        source.clip = snowSteps[index];
        source.Play();
    }
}
```

Для бросков используйте аналогичный выбор трёх вариантов и pitch 0.96–1.04. Музыкальные сигналы сундуков, UI, victory и defeat воспроизводите с pitch 1, чтобы сохранять гармонию. В Enemy / Boss небольшая вариация допустима для ударов, но её лучше не применять к важным телеграфам атак.

## AudioMixer и баланс

Рекомендуемые начальные уровни: Master −3 dB; SFX 0 dB; UI −2 dB; Music −6 dB; Ambient −9 dB. Это дополнительный запас для одновременных голосов; он не заменяет баланс в сцене. При нескольких попаданиях индивидуальные файлы без клиппинга могут суммарно перегрузить мастер, поэтому контролируйте его индикаторы.

Expose параметры `MusicVolume`, `SFXVolume`, `UIVolume`, `AmbientVolume` для настроек игрока. Перевод slider 0–1 в dB: `20f * Mathf.Log10(Mathf.Max(value, 0.0001f))`. Значение 0 превращается в −80 dB. Создайте snapshots `Gameplay`, `Pause`, `Boss`: в Pause ослабьте SFX и музыку, при Boss немного опустите Ambient. При необходимости плавно уменьшайте Music на 3–5 dB во время важных предупреждений босса. Точные уровни выбираются после игрового прослушивания. [Audio Mixer](https://docs.unity3d.com/6000.0/Documentation/Manual/AudioMixer.html).

## Циклы и переходы

Назначьте файл, установите `source.loop = true`, `source.pitch = 1f`, затем `source.Play()`. В пакете шесть циклов: три фоновые композиции, два ambient и колёсный мотор. Не перезапускайте их через Update, таймер или проверку `isPlaying`: это может внести паузы. Не добавляйте fade-in/fade-out на каждом обороте цикла.

При начале/остановке фоновой атмосферы используйте плавное изменение громкости за 0.3–1 s, колёс - за 80–150 ms. При уничтожении снеговика остановите его motor loop. Victory и defeat - одноразовые композиции, для них loop выключен.

Для смены меню/боя/босса используйте два AudioSource и кроссфейд 0.5–1.5 s. Для музыкально точного старта заранее загрузите следующий клип и назначьте `PlayScheduled(AudioSettings.dspTime + запас)`; запас зависит от потока и платформы. [Справка PlayScheduled](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AudioSource.PlayScheduled.html). Собственные OGG границы проверены численно, но поведение после импорта и на целевой платформе необходимо прослушать.

| Композиция | BPM / тональность | Структура |
|---|---|---|
| The Frozen Workshop | 88 / D major, B minor | 32 такта, записанные фортепиано, арфа, глокеншпиль, блокфлейта; мягкие бубенцы |
| Clockwork Blizzard | 132 / D minor, F major | 40 тактов, фортепианный бас, маримба, вибрафон, записанные барабаны, сдержанные колокольчики |
| The Nutcracker King | 148 / D minor | 48 тактов, низкое фортепиано, маримба, литавры и hand chimes; развитие по секциям |
| Christmas Restored | 108 / D major | Короткая праздничная тема, фортепиано, арфа, глокеншпиль и завершающий аккорд |
| The Last Spark | 80 / D minor | Редкая арфа и тихое фортепиано, мягкое затухание механизма |

## Пример сопоставления событий

Полная таблица всех 69 событий - `AUDIO_MANIFEST.csv` (колонки Game event, Relative path). Примеры интеграции:

| Событие | Файл / варианты | Группа / поведение |
|---|---|---|
| Orbi.FootContact | Player/orbi_footstep_snow_01…04.wav | SFX, случайный вариант |
| Orbi.BeginCharge | Player/orbi_snowball_prepare.wav | SFX, один раз при начале |
| Orbi.ChargeReady | Player/orbi_snowball_ready.wav | SFX, один раз при достижении порога |
| Orbi.Throw | Player/orbi_snowball_throw_01…03.wav | SFX, случайный вариант |
| Projectile.HitArmour | Projectiles/snowball_hit_metal.wav | SFX, одна реакция на столкновение |
| Guard.Block | Enemies/enemy_block.wav | SFX, вместо обычного попадания |
| Gunner.Fire / Reload | Enemies/enemy_snow_cannon_fire.wav / enemy_reload.wav | SFX |
| Snowman.MoveStart / Stop | Enemies/enemy_wheel_movement_loop.wav | SFX, loop с fade |
| Boss.PhaseChanged | Boss/boss_phase_transition.wav | SFX, музыка временно тише |
| Boss.GroundSlam | Boss/boss_ground_slam.wav | SFX, момент контакта |
| Chest.Opened | Loot/chest_common_open.wav / chest_rare_open.wav / chest_legendary_open.wav | SFX, по редкости |
| Shop.Purchase | UI/ui_upgrade_purchase.wav | UI; не дублировать upgrade_received без задержки |
| Level.Start | UI/ui_level_start.wav + Music/music_combat_loop.ogg | UI one-shot + Music loop |
| Boss.Encounter | Music/music_boss_loop.ogg | Music, кроссфейд |
| Level.Victory | Music/music_victory.ogg | Music one-shot; ui_victory - альтернативный короткий сигнал |
| Level.Defeat | Music/music_defeat.ogg | Music one-shot; ui_defeat - альтернативный короткий сигнал |
| Exterior / Factory | Ambient/ambient_winter_wind_loop.ogg / ambient_industrial_hum_loop.ogg | Ambient loops |

Не воспроизводите автоматически все близкие сигналы одновременно: например, chest open уже содержит музыкальный reward, а отдельный item_pickup нужен при фактическом подборе. Это сохраняет читаемость.

## Исходники и повторная сборка

Рядом с GameAudio, вне ZIP, находится `Source/`: `dsp.py`, `effects.py`, `acoustic_effects.py`, `sample_bank.py`, активная музыка `score_v11.py`, атмосфера `score.py`, `build.py`, `verify.py`, `credits.py`, зависимости и подробные результаты QA. Записи находятся в Source/Samples, их можно повторно скачать бесплатным скриптом. Сборка:

```text
python -m pip install -r Source/requirements.txt
python Source/fetch_samples.py
python Source/build.py all
python Source/verify.py
```

Запускать из папки Orbi_audio. Сборка перезаписывает соответствующие сгенерированные аудиофайлы и архив; сохраните ручные изменения заранее. Отдельные этапы: `effects`, `ambient`, `music`. Seeds привязаны к именам файлов; для воспроизводимости среды см. `Source/build_environment.json`. Из-за версий DSP/кодека возможны отличия байтов даже при том же музыкальном материале.

Короткий новый фрагмент меню получил положительную оценку пользователя. Полное прослушивание всех 69 файлов и игровой тест не выполнялись; технические результаты и ограничения указаны в QA_REPORT.md. В соседней папке Preview находятся сравнения v1.0/v1.1 с согласованной громкостью, отдельно от игровых ассетов.
