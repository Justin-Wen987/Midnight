using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        enum CardFlight { Discard, Exhaust, ToDraw, Recycle, Deal }

        RectTransform FlightCard(Card card, Vector2 start)
        {
            var preview = CardFace(stage, card, start.x, start.y, 0, true);
            preview.GetComponentInChildren<EventTrigger>().gameObject.SetActive(false);
            return preview;
        }

        void DiscardRemainingHand()
        {
            if (quietMotion && combat.Hand.Count > 0) PlayCue("Discard", .58f, .28f);
            if (quietMotion) return;
            for (int i = 0; i < combat.Hand.Count; i++)
            {
                var face = handFaces[i];
                var card = FlightCard(combat.Hand[i], stage.InverseTransformPoint(face.position));
                card.localRotation = Quaternion.Inverse(stage.rotation) * face.rotation;
                StartCoroutine(FlyCard(card, DiscardPilePoint, CardFlight.Discard, i * .024f));
            }
        }

        bool CueRecycle(int previous, int count, float delay = 0)
        {
            if (combat.Recycles == previous) return false;
            if (quietMotion) { PlayCue("Shuffle", .66f); return false; }
            for (int i = 0; i < Mathf.Min(3, count); i++)
            {
                var back = Panel(stage, "Recycled Cards", DiscardPilePoint.x, DiscardPilePoint.y,
                    56, 78, Color.white);
                back.sprite = HudArt("ShuffleCardBack");
                back.preserveAspect = true;
                back.raycastTarget = false;
                back.rectTransform.localEulerAngles = new Vector3(0, 0, -12 + i * 10);
                StartCoroutine(FlyCard(back.rectTransform, DrawPilePoint, CardFlight.Recycle,
                    delay + i * .045f, bend: i * 27));
            }
            return true;
        }

        void DealNewCards(int first, float delay = 0)
        {
            if (quietMotion && first < handFaces.Count) PlayCue("Deal", .67f, -.27f);
            if (quietMotion) return;
            for (int i = first; i < handFaces.Count; i++)
            {
                var face = handFaces[i];
                var arrival = face.gameObject.AddComponent<CanvasGroup>();
                arrival.alpha = 0;
                var card = FlightCard(combat.Hand[i], DrawPilePoint);
                card.localScale = Vector3.one * .27f;
                card.localEulerAngles = new Vector3(0, 0, -28);
                StartCoroutine(FlyCard(card, stage.InverseTransformPoint(face.position), CardFlight.Deal,
                    delay + (i - first) * .036f, arrival));
            }
        }

        IEnumerator ShowGrantedCardEnteringDraw(Card card, RectTransform battleHand)
        {
            while (battleHand != null && battleHand.gameObject.activeInHierarchy && inspection != null)
                yield return null;
            if (battleHand == null || !battleHand.gameObject.activeInHierarchy) yield break;
            if (quietMotion) { PlayCue("ToDraw", .64f, -.27f); yield break; }

            var preview = FlightCard(card, new Vector2(0, 106));
            yield return FlyCard(preview, DrawPilePoint, CardFlight.ToDraw);
        }

        IEnumerator FlyCard(RectTransform card, Vector2 destination, CardFlight flight, float delay = 0,
            CanvasGroup arrival = null, float bend = 0)
        {
            string cue = flight == CardFlight.Recycle ? "Shuffle" : flight.ToString();
            float pan = destination.x < 0 ? -.31f : .31f;
            if (quietMotion)
            {
                PlayCue(cue, .65f, pan);
                Destroy(card.gameObject);
                if (arrival != null) arrival.alpha = 1;
                yield break;
            }

            var (travel, height, scale, angle, tint) = flight switch
            {
                CardFlight.Exhaust => (.34f, 107f, .13f, 62f, new Color(.99f, .56f, .39f)),
                CardFlight.ToDraw  => (.34f, 103f, .18f, -35f, new Color(.96f, .80f, .53f)),
                CardFlight.Recycle => (.41f, 166f, .52f, -47f, new Color(.99f, .77f, .43f)),
                CardFlight.Deal    => (.25f, 74f, 1f, arrival.transform.parent.localEulerAngles.z, new Color(.97f, .85f, .64f)),
                _                  => (.31f, 101f, .18f, 36f, new Color(.64f, .82f, .91f))
            };
            Vector2 start = card.anchoredPosition;
            float startAngle = card.localEulerAngles.z;
            Vector3 startScale = card.localScale;
            var fade = card.GetComponent<CanvasGroup>();
            if (fade == null) fade = card.gameObject.AddComponent<CanvasGroup>();
            fade.blocksRaycasts = false;
            fade.alpha = delay > 0 ? 0 : 1;
            CardFlightRibbon ribbon = null;
            if (!quietFlash)
            {
                var trail = Rect(stage, "Card Flight Ribbon", 0, 0, 1280, 720);
                ribbon = trail.gameObject.AddComponent<CardFlightRibbon>();
                ribbon.raycastTarget = false;
                ribbon.color = tint;
            }
            bool dealing = flight == CardFlight.Deal;
            System.Func<float, Vector2> path = Position;
            card.SetAsLastSibling();
            bool cuePlayed = false;
            for (float elapsed = 0; elapsed < delay + travel; elapsed += Time.unscaledDeltaTime * tempo)
            {
                if (card == null || !card.gameObject.activeInHierarchy ||
                    (dealing && (arrival == null || !arrival.gameObject.activeInHierarchy))) break;
                if (elapsed >= delay)
                {
                    if (!cuePlayed)
                    {
                        PlayCue(cue, .65f, pan, flight == CardFlight.Recycle ? .40f : .022f);
                        cuePlayed = true;
                    }
                    float t = (elapsed - delay) / travel;
                    card.anchoredPosition = Position(t);
                    float shape = Mathf.SmoothStep(0, 1, t);
                    float tilt = Mathf.Sin(t * Mathf.PI) * Mathf.Sign(destination.x - start.x) * 15;
                    card.localEulerAngles = new Vector3(0, 0, Mathf.LerpAngle(startAngle, angle, shape) + tilt);
                    card.localScale = Vector3.Lerp(startScale, Vector3.one * scale, shape);
                    float handoff = Mathf.InverseLerp(dealing ? .84f : .78f, 1, t);
                    fade.alpha = 1 - handoff;
                    if (dealing) arrival.alpha = handoff;
                    if (ribbon != null) ribbon.SetPath(path, Mathf.Max(0, t - .45f), t, 1);
                }
                yield return null;
            }
            bool landed = card != null && card.gameObject.activeInHierarchy &&
                (!dealing || (arrival != null && arrival.gameObject.activeInHierarchy));
            if (card != null)
            {
                card.gameObject.SetActive(false);
                Destroy(card.gameObject);
            }
            if (arrival != null) arrival.alpha = 1;
            if (landed && !dealing) LandOnPile(destination, tint);
            if (ribbon != null)
            {
                if (landed) StartCoroutine(FadeRibbon());
                else Destroy(ribbon.gameObject);
            }

            IEnumerator FadeRibbon()
            {
                const float time = .11f;
                for (float elapsed = 0; elapsed < time && ribbon != null && ribbon.isActiveAndEnabled;
                    elapsed += Time.unscaledDeltaTime * tempo)
                {
                    float t = elapsed / time;
                    ribbon.SetPath(path, Mathf.Lerp(.55f, .96f, t), 1, 1 - t);
                    yield return null;
                }
                if (ribbon != null) Destroy(ribbon.gameObject);
            }

            Vector2 Position(float t)
            {
                float along = Mathf.SmoothStep(0, 1, t);
                return Vector2.LerpUnclamped(start, destination, along) +
                    Vector2.up * ((height + bend) * 4 * along * (1 - along));
            }
        }
    }
}
