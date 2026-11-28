using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        const string MarqueeGlow = "UI/Screening/OpeningMarqueeGlow";
        const string ProjectorBeam = "UI/Screening/OpeningProjectorBeam";
        static readonly Rect FullArtwork = new Rect(0, 0, 1, 1);

        IEnumerator OpeningReveal(RectTransform item, Vector2 offset, float duration, float delay = 0,
            float angle = 0, float startAlpha = 0)
        {
            if (quietMotion || item == null) yield break;

            var group = item.GetComponent<CanvasGroup>();
            if (group == null) group = item.gameObject.AddComponent<CanvasGroup>();
            var home = item.anchoredPosition;
            var rotation = item.localRotation;
            for (float time = 0; time < delay + duration && item != null && item.gameObject.activeInHierarchy;
                time += Time.unscaledDeltaTime)
            {
                float t = Mathf.Clamp01((time - delay) / duration);
                float ease = 1 - (1 - t) * (1 - t) * (1 - t);
                group.alpha = Mathf.Lerp(startAlpha, 1, ease);
                item.anchoredPosition = home + offset * (1 - ease);
                item.localRotation = rotation * Quaternion.Euler(0, 0, angle * (1 - ease));
                yield return null;
            }
            if (item == null || !item.gameObject.activeInHierarchy) yield break;
            group.alpha = 1;
            item.anchoredPosition = home;
            item.localRotation = rotation;
        }

        void LightLobby(RectTransform title)
        {
            if (!quietMotion) StartCoroutine(OpeningReveal(title, Vector2.zero, .57f, startAlpha: .28f));
            if (quietFlash) return;

            var glow = Picture(stage, MarqueeGlow, 181, 110, 808, 235, FullArtwork,
                new Color(1, .78f, .52f, .15f));
            if (glow == null) return;
            glow.transform.SetSiblingIndex(title.GetSiblingIndex());
            glow.rectTransform.localEulerAngles = new Vector3(0, 0, 13);
            if (!quietMotion) StartCoroutine(Breathe());

            IEnumerator Breathe()
            {
                var origin = glow.rectTransform.anchoredPosition;
                for (float time = 0; glow != null && glow.isActiveAndEnabled; time += Time.unscaledDeltaTime)
                {
                    float warmup = Mathf.SmoothStep(.2f, 1, time / .72f);
                    float phase = Mathf.Sin(time * .94f);
                    glow.color = new Color(1, .78f, .52f, warmup * (.18f + .032f * phase));
                    glow.rectTransform.anchoredPosition = origin + new Vector2(phase * 21, phase * 4);
                    yield return null;
                }
            }
        }

        void StyleLobbyEntry(Button button, Text label)
        {
            var idle = label.rectTransform.anchoredPosition;
            var focus = new[]
            {
                Panel(button.transform, "Menu Focus", -89, 0, 17, 1.5f, Brass),
                Panel(button.transform, "Menu Focus", 89, 0, 17, 1.5f, Brass)
            };
            foreach (var line in focus)
            {
                line.raycastTarget = false;
                line.gameObject.SetActive(false);
            }
            bool pointer = false, pressed = false;
            AddEvent(button.gameObject, EventTriggerType.PointerEnter, _ => { pointer = true; Paint(); });
            AddEvent(button.gameObject, EventTriggerType.PointerExit, _ => { pointer = pressed = false; Paint(); });
            AddEvent(button.gameObject, EventTriggerType.PointerDown, e =>
            {
                pressed = ((PointerEventData)e).button == PointerEventData.InputButton.Left && button.IsInteractable();
                Paint();
            });
            AddEvent(button.gameObject, EventTriggerType.PointerUp, _ => { pressed = false; Paint(); });

            void Paint()
            {
                bool active = button.IsInteractable() && pointer;
                label.color = active ? new Color32(255, 206, 125, 255) : Paper;
                foreach (var line in focus) line.gameObject.SetActive(active);
                if (quietMotion) return;
                label.rectTransform.anchoredPosition = idle + Vector2.down * (pressed ? 2.5f : 0);
                label.rectTransform.localScale = Vector3.one * (pressed ? .96f : 1);
            }
        }

        IEnumerator HoldOpeningComic(RawImage page)
        {
            const float duration = 2.3f;
            if (quietMotion)
            {
                yield return new WaitForSecondsRealtime(duration);
                yield break;
            }

            RawImage beam = null;
            if (!quietFlash && page != null)
            {
                var size = page.rectTransform.sizeDelta;
                beam = Picture(page.transform, ProjectorBeam, size.x * .34f, -size.y * .22f,
                    size.x * .29f, size.y * .37f, FullArtwork, new Color(1, .79f, .48f, 0));
            }
            var shutter = Panel(stage, "Opening Comic Fade", 0, 0, 1280, 720, Color.clear);
            shutter.raycastTarget = false;
            for (float time = 0; time < duration; time += Time.unscaledDeltaTime)
            {
                if (page != null)
                    page.rectTransform.localScale = Vector3.one * (1 + .018f * Mathf.SmoothStep(0, 1, time / 2.1f));
                if (beam != null)
                    beam.color = new Color(1, .79f, .48f, .24f * Mathf.SmoothStep(0, 1, time / .7f) *
                        (1 - Mathf.InverseLerp(1.1f, 2.15f, time)));
                shutter.color = new Color(Ink.r, Ink.g, Ink.b, Mathf.SmoothStep(0, 1, (time - duration + .24f) / .24f));
                yield return null;
            }
        }

        IEnumerator SettleDraftPick(RectTransform card, bool selected)
        {
            var start = card.anchoredPosition;
            var end = Vector2.up * (selected ? 11 : 0);
            float duration = quietMotion ? 0 : .15f;
            for (float time = 0; time < duration && card != null && card.gameObject.activeInHierarchy;
                time += Time.unscaledDeltaTime)
            {
                float t = time / duration;
                float ease = 1 - (1 - t) * (1 - t);
                card.anchoredPosition = Vector2.Lerp(start, end, ease) +
                    Vector2.up * ((selected ? 4 : -2) * Mathf.Sin(Mathf.PI * ease));
                yield return null;
            }
            if (card != null && card.gameObject.activeInHierarchy)
                card.anchoredPosition = quietMotion ? Vector2.zero : end;
        }

    }
}
