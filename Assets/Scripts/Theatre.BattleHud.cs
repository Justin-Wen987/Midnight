using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        readonly RectTransform[] intentBadges = new RectTransform[4];
        readonly RawImage[] intentIcons = new RawImage[4];
        readonly Text[] intentValues = new Text[4];
        readonly List<string> playerOrder = new List<string>();
        readonly List<string> enemyOrder = new List<string>();
        readonly Dictionary<string, Image> badges = new Dictionary<string, Image>();
        readonly Dictionary<string, Image> badgeTips = new Dictionary<string, Image>();
        readonly Dictionary<string, Text> badgeCounts = new Dictionary<string, Text>();
        readonly Dictionary<string, int> shownStatusCounts = new Dictionary<string, int>();
        readonly Dictionary<string, Sprite> hudShapes = new Dictionary<string, Sprite>();
        System.Action readActorTooltip;
        System.Action updateEnemyHover;
        bool CanShowEnemyHover => isBattle && !busy && cancelAim == null && inspection == null &&
            !combat.ChoosingDiscard && combat.EnemyHealth > 0;

        void WireBattleHover(GameObject hit, bool enemy, System.Action<bool> show)
        {
            bool hovered = false;
            void Sync() => show(hovered && hit.activeInHierarchy && (!enemy || CanShowEnemyHover));

            AddEvent(hit, EventTriggerType.PointerEnter, _ =>
            {
                hovered = true;
                Sync();
            });
            AddEvent(hit, EventTriggerType.PointerExit, _ =>
            {
                hovered = false;
                Sync();
            });
            if (enemy) updateEnemyHover += Sync;
        }

        Sprite HudArt(string name, Vector4 border = default)
        {
            if (hudShapes.TryGetValue(name, out var sprite)) return sprite;
            var image = Resources.Load<Texture2D>("UI/Screening/" + name);
            sprite = Sprite.Create(image, new Rect(0, 0, image.width, image.height),
                new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, border);
            hudShapes.Add(name, sprite);
            return sprite;
        }

        Sprite softCardSurface;
        Sprite SoftCardSurface()
        {
            if (softCardSurface != null) return softCardSurface;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                int x = i % size, y = i / size;
                int inset = Mathf.Min(Mathf.Min(x, size - x - 1), Mathf.Min(y, size - y - 1));
                pixels[i] = new Color32(255, 255, 255, inset == 0 ? (byte)0 : inset == 1 ? (byte)130 : (byte)255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            softCardSurface = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f),
                100, 0, SpriteMeshType.FullRect, new Vector4(3, 3, 3, 3));
            return softCardSurface;
        }

        const float TipTextLift = 4;

        Image TipBubble(Transform parent, string name, float x, float y, float w, float h)
        {
            var frame = Panel(parent, name, x, y, w, h, Color.white);
            frame.sprite = HudArt("TooltipBubble", new Vector4(24, 24, 24, 24));
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = 2.5f;
            frame.raycastTarget = false;
            return frame;
        }

        (Image frame, Text title, Text detail) HudTooltip(Transform parent, string name, float x, float y, float w, float h)
        {
            var frame = TipBubble(parent, name, x, y, w, h);
            var title = Label(frame.transform, "", 0, h * .5f - 24 + TipTextLift, w - 32, 24, 19, Brass);
            var detail = Label(frame.transform, "", 0, -19 + TipTextLift, w - 32, h - 68, 16, Paper);
            title.alignment = TextAnchor.MiddleLeft;
            title.fontStyle = FontStyle.Bold;
            detail.alignment = TextAnchor.UpperLeft;
            frame.gameObject.SetActive(false);
            return (frame, title, detail);
        }

        static void FitTip(Image frame, Text title, Text detail, float maxWidth, float maxHeight)
        {
            const float horizontalPadding = 32;
            const float paddingAndTitle = 46;
            float width = Mathf.Clamp(Mathf.Ceil(Mathf.Max(title.preferredWidth, detail.preferredWidth)) + horizontalPadding,
                148, maxWidth);
            float textWidth = width - horizontalPadding;
            title.rectTransform.sizeDelta = new Vector2(textWidth, 24);
            detail.rectTransform.sizeDelta = new Vector2(textWidth, detail.rectTransform.sizeDelta.y);
            float bodyHeight = Mathf.Clamp(Mathf.Ceil(detail.preferredHeight), 18, maxHeight - paddingAndTitle);
            float height = bodyHeight + paddingAndTitle;
            frame.rectTransform.sizeDelta = new Vector2(width, height);
            title.rectTransform.anchoredPosition = new Vector2(0, height * .5f - 20 + TipTextLift);
            detail.rectTransform.sizeDelta = new Vector2(textWidth, bodyHeight);
            detail.rectTransform.anchoredPosition = new Vector2(0, -15 + TipTextLift);
        }

        static readonly Vector2 DrawPilePoint = new Vector2(-570, -303);
        static readonly Vector2 DiscardPilePoint = new Vector2(570, -303);
        static readonly Vector2 ExhaustPilePoint = new Vector2(570, -132);

        static Rect HudGlyph(int cell) => new Rect((cell % 4) * .25f, cell < 4 ? .5f : 0, .25f, .5f);

        static int AttackThreat(int damage, int hits)
        {
            int total = damage * Mathf.Max(1, hits);
            return total <= 6 ? 0 : total <= 12 ? 1 : total <= 18 ? 2 : 3;
        }

        void BuildEnemyIntent()
        {
            var targetArea = Panel(stage, "Enemy Intent", 325, 149, 310, 90, Color.clear);


            for (int i = 0; i < intentBadges.Length; i++)
            {
                var slot = Rect(targetArea.transform, "Intent Badge", 0, 0, 51, 60);
                intentBadges[i] = slot;
                intentIcons[i] = Picture(slot, "UI/BattleGlyphs", 0, 14, 90, 90, HudGlyph(2), Color.white);
                intentValues[i] = Label(slot, "", 0, -24, 65, 26, 21, Paper);
                intentValues[i].fontStyle = FontStyle.Bold;
                OutlineText(intentValues[i]);
            }
            WireActorHover(targetArea.gameObject, true);
        }

        void ReadIntent()
        {
            var move = combat.Intent;
            bool alive = combat.EnemyHealth > 0;
            int damage = combat.IntentDamage;
            int count = (damage > 0 ? 1 : 0) + (move.block > 0 ? 1 : 0) +
                (move.strength > 0 ? 1 : 0) + (move.suppression > 0 ? 1 : 0);
            int next = 0;
            Show(0, 2 + AttackThreat(damage, move.hits), damage,
                move.hits > 1 ? $"{damage}×{move.hits}" : damage.ToString());
            Show(1, 5, move.block, move.block.ToString());
            Show(2, 6, move.strength, $"+{move.strength}");
            Show(3, 7, move.suppression, move.suppression.ToString());


            void Show(int index, int glyph, int value, string label)
            {
                var badge = intentBadges[index];
                bool active = alive && value > 0;
                bool changed = active && (!badge.gameObject.activeSelf || intentValues[index].text != label);
                badge.gameObject.SetActive(active);
                if (!active) return;
                if (changed) PulseHud(badge, .14f);
                badge.anchoredPosition = new Vector2((next++ - (count - 1) * .5f) * 71, 0);
                if (intentIcons[index] != null)
                {
                    var icon = intentIcons[index];
                    bool scythe = index == 0 && glyph == 5;
                    bool guard = index == 1;
                    icon.texture = scythe ? HudArt("Scythe").texture : guard ? HudArt("Guard").texture : art["UI/BattleGlyphs"];
                    icon.uvRect = scythe || guard ? new Rect(0, 0, 1, 1) : HudGlyph(glyph);
                    icon.color = Color.white;
                }
                intentValues[index].text = label;
            }
        }

        (string key, int count, string rules)[] ActorStatuses(bool enemy) => enemy
            ? new[]
            {
                ("灼烧", combat.Burn, StatusRules[2].rules),
                ("易伤", combat.Vulnerable, StatusRules[0].rules),
                ("力量", combat.EnemyStrength, "每段攻击增加等同于力量层数的伤害。"),
                ("终幕", combat.InFinale ? 1 : 0, "进入终幕，切换到下一阶段的招式。")
            }
            : new[]
            {
                ("校准瞄具", combat.Sight ? 1 : 0, "本场战斗每发子弹的直接伤害 +1。"),
                ("压制", combat.Suppression, StatusRules[1].rules)
            };

        void WireActorHover(GameObject hit, bool enemy)
        {
            float maxHeight = enemy ? 184 : 135;
            var (frame, title, detail) = HudTooltip(stage, "Actor Tooltip", enemy ? 35 : -87, 52, 322, maxHeight);
            void RefreshTip()
            {
                title.text = enemy ? combat.Enemy.name : ProjectionistName;
                var lines = ActorStatuses(enemy).Where(item => item.count > 0)
                    .Select(item => $"{item.key}{(item.count > 1 ? $" ×{item.count}" : "")} · {item.rules}").ToList();
                int block = enemy ? combat.EnemyBlock : combat.Block;
                if (block > 0) lines.Insert(0, $"格挡 {block}");
                if (enemy && combat.EnemyHealth > 0)
                    lines.Insert(0, $"{combat.Intent.name} · {MoveEffects(combat.Intent, combat.IntentDamage)}");
                if (!enemy && lines.Count == 0)
                    lines.Add($"生命 {combat.Health}/48");
                detail.text = string.Join("\n", lines);
                detail.resizeTextForBestFit = true;
                detail.resizeTextMinSize = 13;
                detail.resizeTextMaxSize = 17;
                FitTip(frame, title, detail, 322, maxHeight);
            }
            WireBattleHover(hit, enemy, visible =>
            {
                frame.gameObject.SetActive(visible);
                if (visible)
                {
                    RefreshTip();
                    RevealBattleTip(frame);
                    readActorTooltip = RefreshTip;
                }
                else if (readActorTooltip == RefreshTip) readActorTooltip = null;
            });
        }

        void ReadStatuses(bool enemy)
        {
            var order = enemy ? enemyOrder : playerOrder;
            var statuses = ActorStatuses(enemy);
            foreach (var item in statuses)
            {
                bool existing = badges.TryGetValue(item.key, out var badge);
                if (!existing)
                {
                    badge = Panel(stage, item.key, 0, 0, 32, 32, Color.clear);
                    badges.Add(item.key, badge);
                    badge.gameObject.AddComponent<CanvasGroup>();
                    var icon = Panel(badge.transform, "Status Artwork", -2, 1, 34, 34, Color.white);
                    icon.sprite = HudArt(item.key switch
                    {
                        "校准瞄具" => "Sight", "压制" => "Suppression", "力量" => "Strength",
                        "灼烧" => "Burn", "易伤" => "Vulnerable", _ => "Finale"
                    });
                    icon.raycastTarget = false;
                    var count = Label(badge.transform, "", 12, -10, 20, 19, 14, Paper);
                    OutlineText(count);
                    badgeCounts.Add(item.key, count);
                    var (tip, title, detail) = HudTooltip(stage, "Status Tooltip", enemy ? 160 : -180, 4, 292, 126);
                    title.text = item.key;
                    detail.text = item.rules;
                    FitTip(tip, title, detail, 292, 126);
                    WireBattleHover(badge.gameObject, enemy, visible =>
                    {
                        if (visible) RevealBattleTip(tip);
                        else tip.gameObject.SetActive(false);
                    });
                    badgeTips.Add(item.key, tip);
                }
                if (item.count > 0 && !order.Contains(item.key)) order.Add(item.key);
                if (item.count <= 0) order.Remove(item.key);
                if (item.count <= 0) badgeTips[item.key].gameObject.SetActive(false);
                shownStatusCounts.TryGetValue(item.key, out int before);
                shownStatusCounts[item.key] = item.count;
                badge.raycastTarget = item.count > 0;
                if (item.count > 0 && item.count != before)
                {
                    StopHudMotion(badge.rectTransform);
                    badge.GetComponent<CanvasGroup>().alpha = 1;
                    badge.gameObject.SetActive(true);
                    PulseHud(badge.rectTransform);
                    if (existing && item.count > before) CueStatus(item.key, enemy);
                }
                else if (item.count <= 0 && before > 0 && !quietMotion)
                {
                    var group = badge.GetComponent<CanvasGroup>();
                    AnimateHud(badge.rectTransform, .13f, t =>
                    {
                        group.alpha = 1 - t;
                        if (t >= 1) badge.gameObject.SetActive(false);
                    });
                }
                else if (!existing || (item.count <= 0 && !hudMotion.ContainsKey(badge.rectTransform)))
                    badge.gameObject.SetActive(item.count > 0);
                badgeCounts[item.key].text = item.count > 1 ? item.count.ToString() : "";
            }
            for (int i = 0; i < order.Count; i++)
                badges[order[i]].rectTransform.anchoredPosition = new Vector2(
                    (enemy ? 325 : -345) - 103 + 35 * (i % 7), HealthBarY - 26 - 35 * (i / 7));
        }

        void BuildEnergyDisplay()
        {
            var energy = Panel(stage, "Energy", -545, -209, 106, 106, Color.white);
            energy.sprite = HudArt("Cylinder");
            energy.raycastTarget = false;
            ammoText = Label(energy.transform, "", 0, 3, 65, 37, 25, Paper);
            ammoText.fontStyle = FontStyle.Bold;
            OutlineText(ammoText);
        }

    }
}
