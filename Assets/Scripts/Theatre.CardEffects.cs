using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        static readonly Color GuardLight = new Color(.66f, .88f, 1);
        static readonly Color EmberLight = new Color(1, .68f, .39f);
        RectTransform relicCues;

        void CueGuardGain(int amount, bool enemy = false)
        {
            if (amount <= 0) return;
            PlayCue("Guard", .66f, enemy ? .25f : -.25f);
            if (!quietFlash)
            {
                var contact = ActorPoint(enemy ? enemyArt : playerArt, new Vector2(enemy ? 325 : -340, 22), new Vector2(.50f, .48f));
                StartCoroutine(Exposure("GuardImpact", contact, new Vector2(152, 159), 0, GuardLight, .28f, 1.20f, .91f));
            }
            var number = Label(stage, $"格挡 +{amount}", enemy ? 423 : -418, 82, 136, 36, 21, GuardLight);
            number.fontStyle = FontStyle.Bold;
            OutlineText(number);
            StartCoroutine(Float(number));
        }

        void CueReload(int amount, Shell shell)
        {
            if (amount <= 0) return;
            PlayCue("Reload", .87f, -.33f);
            var tint = ShellLight(shell);
            if (!quietFlash)
            {
                Vector2 point = stage.InverseTransformPoint(magazineHud.position);
                StartCoroutine(BattleRing(point, new Vector2(153, 89), tint, .29f));
            }
            if (quietMotion) return;

            for (int i = 0; i < amount; i++)
            {
                var casing = shellIcons[i].rectTransform;
                float delay = i * .023f;
                const float travel = .155f;
                AnimateHud(casing, delay + travel, t =>
                {
                    float u = Mathf.Clamp01((t * (delay + travel) - delay) / travel);
                    float landing = 1 - (1 - u) * (1 - u);
                    casing.anchoredPosition = Vector2.up * (14 * (1 - landing));
                    casing.localScale = Vector3.one * (.84f + .16f * landing + .14f * Mathf.Sin(Mathf.PI * landing));
                });
            }
        }

        IEnumerator CueDrawSkill(float delay)
        {
            var count = drawText;
            if (delay > 0) yield return new WaitForSecondsRealtime(delay / tempo);
            if (count == null || !count.gameObject.activeInHierarchy) yield break;
            PulseHud(count.rectTransform, .20f);
            if (!quietFlash)
                yield return BattleRing(DrawPilePoint + Vector2.up * 4, new Vector2(93, 106), Brass, .23f);
        }

        void CueStatus(string status, bool enemy)
        {
            PlayCue("Status", .59f, enemy ? .28f : -.28f);
            if (quietFlash) return;
            var actor = enemy ? enemyArt : playerArt;
            var center = ActorPoint(actor, new Vector2(enemy ? 325 : -330, 15), new Vector2(.5f, .54f));
            switch (status)
            {
                case "灼烧":
                    StartCoroutine(Exposure("StatusEmbers", center + Vector2.down * 23, new Vector2(111, 101),
                        0, EmberLight, .28f));
                    break;
                case "易伤":
                    StartCoroutine(Exposure("StatusFilmScars", center, new Vector2(133, 125),
                        -7, new Color(1, .68f, .61f), .26f));
                    break;
                case "压制":
                    StartCoroutine(Exposure("StatusFocus", center, new Vector2(123, 111),
                        14, new Color(.73f, .70f, .83f), .26f, 1.25f, .75f));
                    break;
                case "力量":
                    StartCoroutine(Exposure("RelicSeal", center + Vector2.up * 6, Vector2.one * 124, 20,
                        new Color(1, .78f, .44f), .26f, .56f, 1.22f));
                    break;
                case "校准瞄具":
                    StartCoroutine(Exposure("StatusFocus", center, Vector2.one * 133,
                        0, GuardLight, .29f, 1.28f, .82f));
                    break;
            }
        }

        void CueRejectedCard(Card card, RectTransform face)
        {
            ShowPlayBlocked(card);
            if (card.effect != "curse" || quietMotion) return;
            float origin = face.anchoredPosition.x;
            AnimateHud(face, .18f, t =>
                face.anchoredPosition = new Vector2(origin + 6 * Mathf.Sin(4 * Mathf.PI * t) * (1 - t),
                    face.anchoredPosition.y));
        }

        void CueStartingRelics()
        {
            if (relic.HasFlag(Relic.TicketClip) && combat.Hand.Count > 5)
                CueRelic(Relic.TicketClip, "额外抽 1 张");
            if (relic.HasFlag(Relic.Apron) && combat.Block > 0)
            {
                CueRelic(Relic.Apron, $"格挡 +{combat.Block}");
                CueGuardGain(combat.Block);
            }
            if (relic.HasFlag(Relic.SpareTicket) && combat.Energy > 3)
            {
                CueRelic(Relic.SpareTicket, "能量 +1");
                PulseHud(ammoText.rectTransform);
            }
            if (relic.HasFlag(Relic.PiercingCase) && combat.Ammo.Count > 0 && combat.Ammo[0] == Shell.Pierce)
            {
                CueRelic(Relic.PiercingCase, "首发穿甲弹");
                CueReload(1, Shell.Pierce);
            }
        }

        void CueRelic(Relic id, string effect)
        {
            string key = "Triggered Relic " + id;
            if (relicCues == null) relicCues = Rect(stage, "Relic Feedback", 0, 0, 0, 0);
            var root = relicCues;
            foreach (Transform existing in root)
                if (existing.gameObject.activeSelf && existing.Find(key) != null) return;
            PlayCue("Relic", .76f);
            var relicInfo = Array.Find(RelicCatalog, item => item.id == id);
            int cell = 0;
            while (root.Find("Relic Cell " + cell) != null) cell++;
            var slot = Rect(root, "Relic Cell " + cell, -488 + cell % 2 * 180, 232 - cell / 2 * 46, 169, 42);
            var cue = TipBubble(slot, key, 0, 0, 169, 42);
            if (!quietFlash)
                Picture(cue.transform, "UI/Screening/RelicSeal", -62, 0, 39, 39, FullArtwork,
                    new Color(1, .84f, .51f, .85f));
            RelicArtwork(cue.transform, id, -62, 0, 24).raycastTarget = false;
            var title = Label(cue.transform, relicInfo.name, 16, 9, 119, 17, 15, Brass);
            title.fontStyle = FontStyle.Bold;
            Label(cue.transform, effect, 16, -9, 119, 16, 13, Paper);
            StartCoroutine(Show());

            IEnumerator Show()
            {
                var group = cue.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                const float duration = 1.05f;
                for (float time = 0; time < duration && cue != null && cue.isActiveAndEnabled;
                    time += Time.unscaledDeltaTime * tempo)
                {
                    float entrance = Mathf.Clamp01(time / .14f);
                    group.alpha = Mathf.Lerp(.5f, 1, entrance) * (1 - Mathf.InverseLerp(.77f, duration, time));
                    if (!quietMotion)
                        cue.rectTransform.anchoredPosition = Vector2.left * (12 * (1 - entrance) * (1 - entrance));
                    yield return null;
                }
                if (slot != null)
                {
                    slot.gameObject.SetActive(false);
                    Destroy(slot.gameObject);
                }
            }
        }
    }
}
