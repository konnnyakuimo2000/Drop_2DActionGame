using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    public static class EndingPresentation
    {
        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly Color Ink = new Color32(12, 16, 24, 255);

        public static IEnumerator Play(RectTransform canvas, SurvivalState state)
        {
            bool fallen = state == SurvivalState.GameOver;
            bool endured = state == SurvivalState.TimeClear;
            var root = UiKit.Rect(canvas, "Ending");
            UiKit.Stretch(root);
            var shade = UiKit.Picture(root, "Dusk", Lighting.WhitePixel, Ink, false);
            UiKit.Stretch(shade.rectTransform);
            shade.raycastTarget = true;

            var seal = UiKit.Rect(root, "Seal");
            UiKit.Place(seal, Center, new Vector2(0f, 70f), new Vector2(120f, 120f));
            var emblem = PixelIcons.Get(fallen ? PixelIcons.Icon.Heart : endured ? PixelIcons.Icon.Hourglass : PixelIcons.Icon.Crown);
            // 同じ紋章の左右を別々に描き、敗北時は割り、勝利時は結合する
            var halves = new Image[2];
            for (int i = 0; i < halves.Length; i++)
            {
                halves[i] = UiKit.Picture(seal, "Half", emblem, Color.white, false);
                UiKit.Stretch(halves[i].rectTransform);
                halves[i].type = Image.Type.Filled;
                halves[i].fillMethod = Image.FillMethod.Horizontal;
                halves[i].fillOrigin = i;
                halves[i].fillAmount = 0.5f;
            }

            var motes = new Image[18];
            for (int i = 0; i < motes.Length; i++)
            {
                motes[i] = UiKit.Picture(root, "Shard", Lighting.WhitePixel, Color.white, false);
                UiKit.Place(motes[i].rectTransform, Center, Vector2.zero, new Vector2(4f + i % 3 * 2f, 8f + i % 4 * 2f));
            }
            var words = UiKit.Rect(root, "Inscription");
            UiKit.Place(words, Center, new Vector2(0f, -95f), new Vector2(1100f, 170f));
            var group = words.gameObject.AddComponent<CanvasGroup>();
            var heading = fallen ? "You Have Fallen" : endured ? "You Endured" : "The Archmages Have Fallen";
            var color = fallen ? UiKit.DangerColor : UiKit.Accent;
            var title = UiKit.Heading(words, heading, UiKit.TitleSize, color, TextAnchor.MiddleCenter);
            UiKit.Place(title.rectTransform, Center, new Vector2(0f, 24f), new Vector2(1200f, 100f));
            var rule = UiKit.Ornament(words, "Rule", 440f);
            UiKit.Place(rule, Center, new Vector2(0f, -40f), rule.sizeDelta);

            float duration = fallen ? 3.1f : 4.1f;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                shade.color = Color.Lerp(Color.clear, Ink, Mathf.SmoothStep(0f, 1f, t / 1.5f));
                float beat = Mathf.SmoothStep(0f, 1f, (t - 0.45f) / 1.1f);
                float split = fallen ? beat : 1f - beat;
                for (int i = 0; i < halves.Length; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    halves[i].rectTransform.anchoredPosition = new Vector2(side * split * 26f, -split * split * (fallen ? 40f : 12f));
                    halves[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -side * split * 20f);
                    halves[i].color = Color.Lerp(Color.clear, Color.white, Mathf.Clamp01(t * 3f) * (fallen ? 1f - beat * 0.65f : 1f));
                }
                for (int i = 0; i < motes.Length; i++)
                {
                    float flight = Mathf.Clamp01((t - 0.45f - i % 3 * 0.09f) / 1.65f);
                    float a = i * (2f * Mathf.PI / motes.Length);
                    float radius = (fallen ? flight : 1f - flight) * (90f + 24f * (i % 4));
                    Vector2 offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                    offset.y += 70f - (fallen ? flight * flight * 135f : 0f);
                    motes[i].rectTransform.anchoredPosition = offset;
                    motes[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 20f + flight * 60f);
                    motes[i].color = Color.Lerp(Color.clear, color, Mathf.Sin(flight * Mathf.PI));
                }
                group.alpha = Mathf.Clamp01((t - 1.1f) / 0.55f);
                words.anchoredPosition = new Vector2(0f, -95f - 14f * (1f - group.alpha));
                yield return null;
            }
            root.gameObject.SetActive(false);
            Object.Destroy(root.gameObject);
        }

        public static IEnumerator Credits(RectTransform canvas)
        {
            var page = UiKit.Picture(canvas, "Credits", Lighting.WhitePixel, Color.black, false);
            UiKit.Stretch(page.rectTransform);
            page.raycastTarget = true;

            var logo = UiKit.TitleLogo(page.transform);
            UiKit.Place(logo, Center, Vector2.zero, logo.sizeDelta);
            logo.localScale = Vector3.one * 1.75f;
            yield return new WaitForSecondsRealtime(2f);

            string[] names = { "Konjac", "ロロ", "どみんご", "SYOKUN", "カニ", "Claude Opus 5.5", "GPT-6.2 Astra" };
            const float firstNameOffset = 160f;
            const float lineSpacing = 76f;
            const float rollSpeed = 96f;
            float rollHeight = firstNameOffset + names.Length * lineSpacing;
            var roll = UiKit.Rect(page.transform, "CreditRoll");
            // 先頭を画面下端に揃え、最後の行まで同じ速度で送る
            var top = new Vector2(0.5f, 1f);
            UiKit.Place(roll, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(800f, rollHeight), top);
            var heading = UiKit.Label(roll, "Credits", UiKit.TitleSize, UiKit.Accent, TextAnchor.MiddleCenter, false);
            heading.SetTypeface(UiKit.CreditsFont);
            heading.fontSize = 80;
            UiKit.Place(heading.rectTransform, top, Vector2.zero, new Vector2(800f, 110f));
            for (int i = 0; i < names.Length; i++)
            {
                var name = UiKit.Label(roll, names[i], UiKit.Body, UiKit.TextColor, TextAnchor.MiddleCenter, false);
                name.SetTypeface(UiKit.CreditsFont);
                name.fontSize = 48;
                UiKit.Place(name.rectTransform, top, new Vector2(0f, -firstNameOffset - i * lineSpacing), new Vector2(780f, lineSpacing));
            }

            var screen = canvas.GetComponentInParent<Canvas>();
            for (float y = 0f; y < page.rectTransform.rect.height + rollHeight; y += rollSpeed * Time.unscaledDeltaTime)
            {
                float scale = screen.scaleFactor;
                float offset = Mathf.Round(y * scale) / scale;
                logo.anchoredPosition = new Vector2(0f, offset);
                roll.anchoredPosition = new Vector2(0f, offset);
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.6f);
            page.gameObject.SetActive(false);
            Object.Destroy(page.gameObject);
        }
    }
}
