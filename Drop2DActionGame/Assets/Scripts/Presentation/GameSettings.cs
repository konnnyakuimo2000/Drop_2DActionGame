using System;
using UnityEngine;

namespace Drop
{
    // 音量・画面のゆれ・フルスクリーンの設定。PlayerPrefs に保存する
    public static class GameSettings
    {
        private const string MusicKey = "drop.musicVolume";
        private const string SfxKey = "drop.sfxVolume";
        private const string ShakeKey = "drop.screenShake";

        public static event Action Changed;
        public static event Action LanguageChanged;
        private static bool? japanese;

        public static bool Japanese
        {
            get => japanese ??= PlayerPrefs.GetInt("drop.japanese", 0) == 1;
            set
            {
                if (Japanese == value) return;
                japanese = value;
                PlayerPrefs.SetInt("drop.japanese", value ? 1 : 0);
                PlayerPrefs.Save();
                LanguageChanged?.Invoke();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            japanese = null;
            Changed = null;
            LanguageChanged = null;
        }

        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat(MusicKey, 0.55f);
            set => Save(MusicKey, Mathf.Clamp01(value));
        }

        public static float SfxVolume
        {
            get => PlayerPrefs.GetFloat(SfxKey, 0.8f);
            set => Save(SfxKey, Mathf.Clamp01(value));
        }

        public static bool ScreenShake
        {
            get => PlayerPrefs.GetInt(ShakeKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(ShakeKey, value ? 1 : 0);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static bool Fullscreen
        {
            get => Screen.fullScreen;
            set
            {
                Screen.fullScreen = value;
                Changed?.Invoke();
            }
        }

        private static void Save(string key, float value)
        {
            PlayerPrefs.SetFloat(key, value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
