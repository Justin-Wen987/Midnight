using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        IEnumerator RoomAtmosphere(RawImage scene, string artwork)
        {
            var size = scene.rectTransform.sizeDelta;
            ProjectorReel reel = null;
            RawImage glow = null;
            if (artwork == "EditingRoom")
            {
                var region = new Rect(.106f, .446f, .163f, .034f);
                var center = region.center - Vector2.one * .5f;
                reel = Rect(scene.transform, "Editing reel", center.x * size.x, center.y * size.y,
                    region.width * size.x, region.height * size.y).gameObject.AddComponent<ProjectorReel>();
                reel.texture = scene.texture;
                reel.uvRect = region;
                reel.raycastTarget = false;
            }
            else if (!quietFlash)
            {
                bool pendant = artwork == "EquipmentRoom";
                glow = Picture(scene.transform, "UI/Screening/" + RoomLight, (pendant ? .225f : 0) * size.x,
                    (pendant ? .27f : .12f) * size.y, size.x * .48f, size.y * .30f, FullArtwork, Color.clear);
                if (glow != null) glow.raycastTarget = false;
            }
            for (float time = 0; scene != null && scene.gameObject.activeInHierarchy && (glow != null || reel != null); time += Time.unscaledDeltaTime)
            {
                if (reel != null) reel.SetPhase(time * .36f);
                if (glow != null) glow.color = new Color(1, .82f, .55f, .046f + .025f * Mathf.Sin(time * .81f));
                yield return null;
            }
        }

        const string PackSeal = "PackSeal";
        const string RoomLight = "RoomLight";
        const string ServiceStamp = "ServiceRoundImprint";
        const string ServiceStampTool = "ServiceStampFront";
        static readonly Vector2 DeckRegisterPoint = new Vector2(489, 322);
        Image roomAction;
        int lastRouteAct = -1;
        float lastRouteX;

        void AnimateRoute(RectTransform guide, float destination)
        {
            var marker = Label(guide, "▲", destination, -30, 17, 15, 12, Brass);
            marker.gameObject.name = "Route Position";
            marker.raycastTarget = false;
            if (lastRouteAct >= 0 && (lastRouteAct != Act || Mathf.Abs(lastRouteX - destination) > 1))
                PlayCue("Route", .57f);
            if (lastRouteAct == Act && Mathf.Abs(lastRouteX - destination) > 1 && !quietMotion)
            {
                float from = lastRouteX;
                AnimateHud(marker.rectTransform, .26f, t =>
                {
                    float x = Mathf.Lerp(from, destination, Mathf.SmoothStep(0, 1, t));
                    marker.rectTransform.anchoredPosition = new Vector2(x, -30 + 6 * Mathf.Sin(Mathf.PI * t));
                });
            }
            else if (lastRouteAct != Act && !quietMotion)
                StartCoroutine(OpeningReveal(marker.rectTransform, Vector2.down * 6, .19f));
            lastRouteAct = Act;
            lastRouteX = destination;
        }

        void RoomArrive(RectTransform item, Vector2 offset, float delay, float duration = .24f)
        {
            if (quietMotion) return;
            var group = item.gameObject.AddComponent<CanvasGroup>();
            var home = item.anchoredPosition;
            AnimateHud(item, duration + delay, t =>
            {
                float progress = Mathf.InverseLerp(delay, duration + delay, t * (duration + delay));
                float ease = 1 - Mathf.Pow(1 - progress, 3);
                item.anchoredPosition = home + offset * (1 - ease);
                group.alpha = Mathf.Min(1, progress * 1.3f);
                group.blocksRaycasts = progress >= .58f;
            });
        }

        void RoomFlash(string art, Vector2 at, Vector2 size, Color tint, float duration, float angle = 0,
            float initial = .82f, float final = 1.19f)
        {
            if (!quietFlash) StartCoroutine(Exposure(art, at, size, angle, tint, duration, initial, final));
        }

        void RevealUpgrade(RectTransform card)
        {
            PlayCue("Upgrade", .83f);
            RoomArrive(card, new Vector2(-13, 2), .035f, .20f);
            if (quietFlash) return;
            var mask = Rect(stage, "Upgrade Wipe", 435, 8, 118, 154);
            mask.gameObject.AddComponent<RectMask2D>();
            var shine = Picture(mask, "UI/Screening/" + RoomLight, -112, 4, 104, 180, FullArtwork, Color.clear);
            if (shine == null)
            {
                Destroy(mask.gameObject);
                return;
            }
            shine.rectTransform.localEulerAngles = new Vector3(0, 0, -22);
            AnimateHud(shine.rectTransform, .27f, t =>
            {
                float progress = Mathf.SmoothStep(0, 1, t);
                shine.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-112, 112, progress), 4);
                shine.color = new Color(1, .83f, .59f, .77f * Mathf.Sin(t * Mathf.PI));
                if (t >= 1) Destroy(mask.gameObject);
            });
        }

        void ShowChestOpening(RawImage open)
        {
            PlayCue("Chest", .86f);
            if (quietMotion || open == null) return;
            var pose = open.rectTransform;
            var closed = Picture(stage, "UI/Rooms/TreasureClosed", pose.anchoredPosition.x, pose.anchoredPosition.y,
                pose.sizeDelta.x, pose.sizeDelta.y, FullArtwork, Color.white);
            if (closed == null)
            {
                RoomFlash(RoomLight, new Vector2(-363, -33), new Vector2(360, 215), new Color(1, .82f, .47f), .48f, 6);
                return;
            }
            closed.transform.SetSiblingIndex(open.transform.GetSiblingIndex() + 1);
            StartCoroutine(Open());

            IEnumerator Open()
            {
                yield return new WaitForSecondsRealtime(.10f / tempo);
                if (closed == null || !closed.isActiveAndEnabled) yield break;
                RoomFlash(RoomLight, new Vector2(-363, -33), new Vector2(360, 215),
                    new Color(1, .82f, .47f), .51f, 6);
                for (float time = 0; time < .20f && closed != null && closed.isActiveAndEnabled;
                    time += Time.unscaledDeltaTime * tempo)
                {
                    closed.color = new Color(1, 1, 1, 1 - Mathf.SmoothStep(0, 1, time / .20f));
                    yield return null;
                }
                if (closed != null) Destroy(closed.gameObject);
            }
        }

        void RunRoomAction(float duration, Action after)
        {
            if (roomAction != null) return;
            if (quietMotion)
            {
                after();
                return;
            }
            roomAction = Panel(stage, "Room Action", 0, 0, 1280, 720, Color.clear);
            var shield = roomAction;
            busy = true;
            StartCoroutine(Complete());

            IEnumerator Complete()
            {
                yield return new WaitForSecondsRealtime(duration / tempo);
                if (shield == null || !shield.isActiveAndEnabled) yield break;
                shield.gameObject.SetActive(false);
                Destroy(shield.gameObject);
                roomAction = null;
                busy = false;
                after();
            }
        }

        void BringPackCardToDeck(Card card, RectTransform candidate, Action after)
        {
            PlayCue("ToDraw", .72f, -.22f);
            if (roomAction != null) return;
            if (!quietMotion)
            {
                var copy = RoomCard(card, stage.InverseTransformPoint(candidate.position), 1.27f);
                StartCoroutine(FlyCard(copy, DeckRegisterPoint, CardFlight.ToDraw, bend: -49));
                RoomFlash(RoomLight, stage.InverseTransformPoint(candidate.position), new Vector2(228, 98),
                    new Color(1, .80f, .53f), .24f, -10);
                candidate.gameObject.SetActive(false);
            }
            RunRoomAction(.36f, after);
        }

        RectTransform RoomCard(Card card, Vector2 origin, float scale)
        {
            var pick = CardFace(stage, card, origin.x, origin.y, 0, false);
            pick.gameObject.SetActive(false);
            var slot = (RectTransform)pick.parent;
            slot.localScale = Vector3.one * scale;
            return slot;
        }

        void RoomCardRemoved(Card card, Vector2 point, float scale, bool cut, Action after)
        {
            PlayCue("Remove", .78f);
            if (roomAction != null) return;
            if (!quietMotion)
            {
                var preview = RoomCard(card, point, scale);
                RoomFlash(cut ? "StatusFilmScars" : RoomLight, point, new Vector2(225, cut ? 225 : 105),
                    cut ? new Color(1, .61f, .48f) : new Color(1, .80f, .57f), .26f, cut ? -18 : 6);
                RoomRetract(preview, cut ? new Vector2(0, -24) : new Vector2(119, -29), .24f, cut);
            }
            RunRoomAction(.26f, after);
        }

        void RoomRetract(RectTransform item, Vector2 offset, float duration, bool flatten = false)
        {
            if (item == null || quietMotion) return;
            var group = item.GetComponent<CanvasGroup>();
            if (group == null) group = item.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var home = item.anchoredPosition;
            var size = item.localScale;
            float alpha = group.alpha;
            AnimateHud(item, duration, t =>
            {
                float travel = t * t;
                item.anchoredPosition = home + offset * travel;
                item.localScale = Vector3.Scale(size, new Vector3(1 - travel * .56f, 1 - travel * (flatten ? .94f : .56f), 1));
                group.alpha = alpha * (1 - travel);
            });
        }

        void DrawServiceStamp(Transform parent, Vector2 center, bool animate)
        {
            var tint = new Color(1f, .95f, .90f, .96f);
            var ink = Picture(parent, $"UI/Screening/{runCharacterId}ServiceStamp", center.x, center.y, 94, 94,
                FullArtwork, tint);
            if (ink == null)
                ink = Picture(parent, "UI/Screening/" + ServiceStamp, center.x, center.y, 94, 94, FullArtwork, tint);
            if (ink == null || !animate) return;
            if (quietMotion) { PlayCue("Stamp", .84f); return; }
            var tool = Picture(parent, "UI/Screening/" + ServiceStampTool, center.x, center.y, 116, 116,
                FullArtwork, Color.white);
            if (tool == null) { PlayCue("Stamp", .84f); return; }

            var edge = Picture(tool.transform, "UI/Screening/ServiceStampOblique", 0, 8, 116, 116,
                FullArtwork, Color.clear);
            ink.enabled = false;
            var stamp = tool.rectTransform;
            AnimateHud(stamp, .78f, progress =>
            {
                const float contact = .29f, lift = .64f;
                if (progress < contact)
                {
                    float approach = progress / contact;
                    float travel = approach * approach;
                    stamp.anchoredPosition = center + Vector2.up * (81 * (1 - travel));
                    stamp.localScale = Vector3.one * Mathf.Lerp(1.20f, 1, travel);
                    SetPose(1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.44f, .95f, approach)),
                        Mathf.SmoothStep(0, 1, approach / .29f));
                    return;
                }

                if (!ink.enabled) PlayCue("Stamp", .84f);
                ink.enabled = true;
                if (progress < lift)
                {
                    float settle = Mathf.InverseLerp(contact, lift, progress);
                    stamp.anchoredPosition = center;
                    stamp.localScale = Vector3.one * (1 - .027f * Mathf.Sin(settle * Mathf.PI));
                    SetPose(0, 1);
                    return;
                }

                float away = Mathf.InverseLerp(lift, 1, progress);
                float slide = away * away;
                stamp.localScale = Vector3.one * Mathf.Lerp(1, 1.19f, away);
                stamp.anchoredPosition = center + Vector2.up * (95 * slide);
                SetPose(Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .44f, away)), 1 - Mathf.InverseLerp(.68f, 1, away));
                if (progress >= 1) Destroy(tool.gameObject);
            });

            void SetPose(float tilted, float opacity)
            {
                tool.color = new Color(1, 1, 1, edge == null ? opacity : opacity * (1 - tilted));
                if (edge != null) edge.color = new Color(1, 1, 1, opacity * tilted);
            }
        }

        void RefillRoomVitals(int previous, int health, Vector2 point, Text readout = null, RectTransform fill = null)
        {
            if (previous == health) return;
            PlayCue(health > previous ? "Heal" : "Impact", .64f);
            var tone = previous < health ? new Color(1, .82f, .53f) : new Color(1, .55f, .41f);
            RoomFlash(RoomLight, point + new Vector2(0, -11), new Vector2(460, 156), tone, .42f);
            var label = Label(stage, $"{(health > previous ? "+" : "−")}{Mathf.Abs(health - previous)} 生命",
                point.x, point.y + 28, 270, 47, 29, tone);
            label.gameObject.name = "Room Health Change";
            label.fontStyle = FontStyle.Bold;
            OutlineText(label);
            StartCoroutine(Float(label));

            var counter = readout != null ? readout : headerHealth;
            AnimateHud(counter.rectTransform, .32f, t =>
            {
                int visible = Mathf.RoundToInt(Mathf.Lerp(previous, health, Mathf.SmoothStep(0, 1, t)));
                counter.text = readout != null ? $"生命 {visible} / 48" : $"{visible}/48";
                if (fill != null) fill.sizeDelta = new Vector2(316 * visible / 48f, 5);
            });
        }

        (Text value, RectTransform fill) DrawRoomVitals(float x, float y)
        {
            var value = Label(stage, $"生命 {runHealth} / 48", x, y, 450, 45, 24, Brass);
            var track = Panel(stage, "Room Health Track", x, y - 26, 316, 9, new Color32(46, 25, 20, 255));
            track.raycastTarget = false;
            var fill = Panel(track.transform, "Room Health Fill", 0, 0, 316 * runHealth / 48f, 5, new Color32(213, 163, 104, 255));
            fill.raycastTarget = false;
            fill.rectTransform.anchorMin = fill.rectTransform.anchorMax = new Vector2(0, .5f);
            fill.rectTransform.pivot = new Vector2(0, .5f);
            fill.rectTransform.anchoredPosition = Vector2.zero;
            return (value, fill.rectTransform);
        }
    }
}
