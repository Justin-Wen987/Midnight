using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        readonly Dictionary<RectTransform, Coroutine> hudMotion = new Dictionary<RectTransform, Coroutine>();
        Image playerDamageTrail;
        Text discardCount;
        Button discardConfirm;
        RectTransform magazineHud;
        bool readyToEndTurn;

        static bool IsSkillDrop(Vector2 point) => point.y > -100 && Mathf.Abs(point.x) < 610;

        void SpaceHandNeighbors(int index, bool open)
        {
            if (quietMotion) return;
            for (int i = Mathf.Max(0, index - 1); i <= Mathf.Min(handFaces.Count - 1, index + 1); i++)
            {
                var neighbor = handFaces[i];
                if (i == index || neighbor == null || neighbor.parent == stage) continue;
                float from = neighbor.anchoredPosition.x;
                float to = open ? (i < index ? -7 : 7) : 0;
                AnimateHud(neighbor, .12f, t =>
                    neighbor.anchoredPosition = new Vector2(Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t)),
                        neighbor.anchoredPosition.y));
            }
        }

        void StopHudMotion()
        {
            foreach (var motion in hudMotion.Values) StopCoroutine(motion);
            hudMotion.Clear();
        }

        void StopHudMotion(RectTransform item)
        {
            if (!hudMotion.TryGetValue(item, out var previous)) return;
            StopCoroutine(previous);
            hudMotion.Remove(item);
        }

        void AnimateHud(RectTransform item, float duration, Action<float> show)
        {
            StopHudMotion(item);
            if (quietMotion)
            {
                show(1);
                return;
            }
            hudMotion[item] = StartCoroutine(Animate());

            IEnumerator Animate()
            {
                for (float time = 0; time < duration && item != null; time += Time.unscaledDeltaTime * tempo)
                {
                    show(time / duration);
                    yield return null;
                }
                if (item != null) show(1);
                hudMotion.Remove(item);
            }
        }

        void PulseHud(RectTransform item, float scale = .13f)
        {
            AnimateHud(item, .18f, t => item.localScale = Vector3.one * (1 + scale * (1 - t) * (1 - t)));
        }

        void RevealBattleTip(Image tip)
        {
            tip.gameObject.SetActive(true);
            tip.transform.SetAsLastSibling();
            var group = tip.GetComponent<CanvasGroup>();
            if (group == null) group = tip.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            AnimateHud(tip.rectTransform, .11f, t => group.alpha = Mathf.Lerp(.54f, 1, t));
        }

        void LandOnPile(Vector2 destination, Color tint)
        {
            if (destination == DeckRegisterPoint)
            {
                if (!quietFlash)
                    StartCoroutine(BattleRing(destination, new Vector2(73, 67), tint, .17f));
                return;
            }
            if (destination != DiscardPilePoint && destination != ExhaustPilePoint && destination != DrawPilePoint) return;
            var count = destination == DiscardPilePoint ? discardText :
                destination == ExhaustPilePoint ? exhaustText : drawText;
            if (count == null) return;
            PulseHud(count.rectTransform, .19f);
            if (!quietFlash) StartCoroutine(BattleRing(destination + Vector2.up * 2, new Vector2(92, 104), tint, .19f));
        }

        IEnumerator BattleRing(Vector2 point, Vector2 size, Color tint, float duration)
        {
            var ring = Picture(stage, "UI/Screening/BattleCueRing", point.x, point.y, size.x, size.y, FullArtwork, tint);
            if (ring == null) yield break;
            for (float elapsed = 0; elapsed < duration && ring != null && ring.isActiveAndEnabled;
                elapsed += Time.unscaledDeltaTime * tempo)
            {
                float t = elapsed / duration;
                if (!quietMotion) ring.rectTransform.localScale = Vector3.one * Mathf.Lerp(.78f, 1.18f, t);
                ring.color = new Color(tint.r, tint.g, tint.b, .80f * (1 - t) * (1 - t));
                yield return null;
            }
            if (ring != null) Destroy(ring.gameObject);
        }

        void PointToBlockedResource(Card card, string message)
        {
            bool energy = message == "能量不足";
            if (!energy && message != "弹匣已空" && card.effect is not ("reload" or "fire" or "pierce")) return;
            var indicator = energy ? ammoText.rectTransform : magazineHud;
            if (indicator == null) return;
            PulseHud(indicator, .11f);
            if (quietFlash) return;
            Vector2 center = stage.InverseTransformPoint(indicator.position);
            StartCoroutine(BattleRing(center, energy ? new Vector2(115, 143) : new Vector2(152, 91),
                new Color(1f, .59f, .28f), .29f));
        }

        void EaseHealthBar(Image frame, Image fill, Text value, string next, float width)
        {
            var rect = fill.rectTransform;
            float from = rect.sizeDelta.x;
            bool changed = isBattle && !string.IsNullOrEmpty(value.text) && value.text != next;
            if (string.IsNullOrEmpty(value.text) || !isBattle || quietMotion)
            {
                SetWidth(width);
                return;
            }
            if (!changed) return;

            if (fill == playerHealth && width < from && playerDamageTrail != null)
            {
                var trail = playerDamageTrail;
                trail.gameObject.SetActive(true);
                float left = -HealthFillWidth / 2 + width;
                trail.rectTransform.anchoredPosition = new Vector2(left + (from - width) / 2, 0);
                trail.rectTransform.sizeDelta = new Vector2(from - width, 11);
                AnimateHud(trail.rectTransform, .34f, t =>
                {
                    trail.color = new Color(.93f, .50f, .29f, 1 - Mathf.InverseLerp(.35f, 1, t));
                    if (t >= 1) trail.gameObject.SetActive(false);
                });
            }
            AnimateHud(rect, .19f, t => SetWidth(Mathf.Lerp(from, width, 1 - (1 - t) * (1 - t))));

            void SetWidth(float size)
            {
                rect.sizeDelta = new Vector2(size, 11);
                rect.anchoredPosition = new Vector2(frame.rectTransform.anchoredPosition.x -
                    (HealthFillWidth - size) / 2, HealthBarY);
            }
        }
    }
}
