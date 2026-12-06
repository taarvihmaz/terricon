using UnityEngine;
using WinterCourtAudio;

namespace WinterCourtRun
{
    public static class RunFeedback
    {
        public static bool Play(string key, Vector3 position = default)
        {
            GameAudio audio = GameAudio.Instance;
            if (audio == null || string.IsNullOrEmpty(key)) return false;

            if (key == "result.victory")
                return audio.SetMusic("music_victory") || audio.Play("ui_victory", position);
            if (key == "result.defeat")
                return audio.SetMusic("music_defeat") || audio.Play("ui_defeat", position);

            string cue = key switch
            {
                "chest.drop" => "chest_drop",
                "chest.open.common" => "chest_common_open",
                "chest.open.rare" => "chest_rare_open",
                "chest.open.legendary" => "chest_legendary_open",
                "currency.pickup" => "currency_pickup",
                "loot.received" => "item_pickup",
                "upgrade.reward" => "upgrade_received",
                "upgrade.purchase" => "ui_upgrade_purchase",
                "upgrade.error" => "ui_error",
                "ui.click" => "ui_click",
                "ui.hover" => "ui_hover",
                "wave.tick" => "wave_countdown",
                "wave.start" => "ui_level_start",
                "gate.open" => "door_open",
                _ => key
            };
            return audio.Play(cue, position);
        }
    }
}
