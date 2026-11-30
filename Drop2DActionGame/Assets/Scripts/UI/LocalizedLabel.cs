using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // 元の表記を保持し、非表示だった画面も開き直した時点で言語を合わせる。
    public class LocalizedLabel : Text
    {
        private string english;
        private string japanese;
        private Font originalFont;

        public override string text
        {
            get => base.text;
            set => SetWords(value);
        }

        public void SetWords(string source, string translation = null)
        {
            if (english == source && japanese == translation && originalFont != null) return;
            english = source;
            japanese = translation;
            RefreshLanguage();
        }

        public void SetTypeface(Font typeface)
        {
            originalFont = typeface;
            RefreshLanguage();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            GameSettings.LanguageChanged += RefreshLanguage;
            RefreshLanguage();
        }

        protected override void OnDisable()
        {
            GameSettings.LanguageChanged -= RefreshLanguage;
            base.OnDisable();
        }

        public void RefreshLanguage()
        {
            if (originalFont == null) return;
            string value = GameSettings.Japanese ? japanese ?? GameText.Japanese(english) : english;
            font = value != english ? UiKit.CreditsFont : originalFont;
            base.text = value ?? "";
        }
    }
}
