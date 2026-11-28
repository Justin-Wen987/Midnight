using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        void RevealSurface(RectTransform surface)
        {
            if (quietMotion) return;
            var group = surface.GetComponent<CanvasGroup>();
            if (group == null) group = surface.gameObject.AddComponent<CanvasGroup>();
            AnimateHud(surface, .15f, t => group.alpha = Mathf.SmoothStep(0, 1, t));
        }

        void RetireSurface(RectTransform surface)
        {
            if (quietMotion)
            {
                surface.gameObject.SetActive(false);
                Destroy(surface.gameObject);
                return;
            }
            var group = surface.GetComponent<CanvasGroup>();
            if (group == null) group = surface.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            float opacity = group.alpha;
            AnimateHud(surface, .12f, t =>
            {
                group.alpha = opacity * (1 - t);
                if (t >= 1)
                {
                    surface.gameObject.SetActive(false);
                    Destroy(surface.gameObject);
                }
            });
        }

        void ShowEnding(bool won)
        {
            SetSoundscape(won ? "Victory" : "Interrupted", null, loop: false);
            if (quietMotion)
            {
                ShowRunReport(won);
                return;
            }

            Backdrop("backdrop", new Color(.15f, .13f, .13f));
            var scene = Rect(stage, "Ending Sequence", 0, 0, 1280, 720);
            var art = Picture(scene, "UI/Screening/" + (won ? runCharacterId + "EndingVictory" : "EndingInterrupted"),
                0, 0, 1280, 720, FullArtwork, Color.white);
            if (art != null)
            {
                float aspect = (float)art.texture.width / art.texture.height;
                if (aspect > 16f / 9) art.uvRect = new Rect((1 - (16f / 9) / aspect) / 2, 0, (16f / 9) / aspect, 1);
                else
                {
                    float height = aspect / (16f / 9);
                    art.uvRect = new Rect(0, (1 - height) / 2, 1, height);
                }
            }
            if (won && art == null)
            {
                var portrait = Picture(scene, "Actors/" + runCharacterId + "Select", 305, 0, 550, 605, FullArtwork, Color.white);
                if (portrait != null) FitEnemyTexture(portrait, 550, 605);
            }
            var veil = Panel(scene, "Ending Light", 0, 0, 1280, 720, Color.clear);
            var top = Panel(scene, "Top Matte", 0, 360, 1280, 0, Ink);
            var bottom = Panel(scene, "Bottom Matte", 0, -360, 1280, 0, Ink);
            veil.raycastTarget = top.raycastTarget = bottom.raycastTarget = false;
            var title = Label(scene, won ? "散场" : "放映中断", 0, 80, 620, 68, 46, won && art != null ? Ink : Paper);
            title.fontStyle = FontStyle.Bold;
            if (!won) OutlineText(title);
            bool finished = false;
            var skip = ReplayButton("查看结算", 500, -268, 166, Finish, scene);
            skip.image.sprite = HudArt("SettingsTabRest");
            var titleGroup = title.gameObject.AddComponent<CanvasGroup>();
            StartCoroutine(Project());

            void Finish()
            {
                if (finished || scene == null || !scene.gameObject.activeInHierarchy) return;
                finished = true;
                ShowRunReport(won);
            }

            IEnumerator Project()
            {
                float closeAt = won ? 2.55f : 1.48f;
                float closedAt = closeAt + (won ? .90f : .30f);
                float duration = closedAt + (won ? .28f : .62f);
                bool sounded = false;
                for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
                {
                    if (finished || scene == null || !scene.gameObject.activeInHierarchy) yield break;
                    float reveal = Mathf.SmoothStep(0, 1, elapsed / (won ? .67f : .34f));
                    float close = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(closeAt, closedAt, elapsed));
                    if (!sounded && elapsed >= closeAt)
                    {
                        sounded = true;
                        PlayCue(won ? "Page" : "Panel", won ? .32f : .58f);
                    }
                    float matte = Mathf.Lerp(won ? 290 : 110, 30, reveal) + 330 * close;
                    top.rectTransform.sizeDelta = bottom.rectTransform.sizeDelta = new Vector2(1280, matte);
                    top.rectTransform.anchoredPosition = new Vector2(0, 360 - matte / 2);
                    bottom.rectTransform.anchoredPosition = new Vector2(0, -360 + matte / 2);
                    veil.color = new Color(.04f, .022f, .02f, Mathf.Lerp(.91f, won ? .06f : .23f, reveal) +
                        (won ? .15f : .6f) * close);
                    if (art != null) art.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.06f, elapsed / duration);
                    titleGroup.alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.38f, .82f, elapsed)) * (1 - close);
                    yield return null;
                }
                Finish();
            }
        }

        void RevealReportValue(Text number, int value, float delay)
        {
            if (quietMotion || value == 0) return;
            AnimateHud(number.rectTransform, .32f + delay, t =>
            {
                float elapsed = t * (.32f + delay);
                float progress = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(delay, .32f + delay, elapsed));
                number.text = Mathf.RoundToInt(value * progress).ToString();
            });
        }
    }
}
