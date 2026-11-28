using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        (string art, float windup, float reach, float recovery, float width, float angle, Color light) EnemyAttackMotion()
        {
            var gold = new Color(1f, .80f, .57f);
            var red = new Color(1f, .66f, .53f);
            var silver = new Color(.76f, .88f, 1f);
            return (combat.Enemy.art, combat.Intent.name) switch
            {
                ("Enemies/ScreenMaster", "关灯") => ("OpeningProjectorBeam", .22f, 4, .27f, 735, 0, gold),
                ("Enemies/ScreenMaster", "终幕齐落") => ("CurtainWhip", .21f, 54, .28f, 365, 21, red),
                ("Enemies/ScreenMaster", "压片") => ("DamageImpact", .21f, 53, .26f, 232, 164, gold),
                ("Enemies/ScreenMaster", _) => ("FilmWhip", .18f, 46, .24f, 300, -20, gold),
                ("Actors/ScrappedReel", _) => ("FilmWhip", .12f, 37, .18f, 198, -12, gold),
                ("Enemies/CurtainGuard", "甩幕") => ("CurtainWhip", .15f, 42, .22f, 270, -19, red),
                ("Enemies/CurtainGuard", _) => ("CurtainWhip", .14f, 35, .21f, 236, 17, red),
                ("Enemies/SealSplicer", _) => ("StatusFilmScars", .13f, 37, .21f, 154, 20, gold),
                ("Enemies/RewindMachine", _) => ("FilmWhip", .18f, 49, .24f, 270, 26, gold),
                ("Enemies/GlassDouble", _) => ("StatusFilmScars", .12f, 31, .22f, 154, -24, silver),
                ("Enemies/IronFrame", _) => ("DamageImpact", .19f, 55, .24f, 176, 165, silver),
                ("Enemies/FilmJoiner", _) => ("StatusFilmScars", .11f, 42, .18f, 143, 37, gold),
                ("Enemies/TakeupReel", _) => ("FilmWhip", .15f, 47, .23f, 235, -23, red),
                ("Enemies/PaperShadow", _) => ("EnemySwipe", .13f, 28, .20f, 150, 32, silver),
                ("D04", _) => ("OpeningProjectorBeam", .17f, 7, .21f, 720, 0, gold),
                ("Enemies/CurtainWinch", _) => ("CurtainWhip", .19f, 47, .24f, 306, -10, gold),
                _ => ("EnemySwipe", .10f, 42, .195f, 150, 0, red)
            };
        }

        void StartBattleAtmosphere()
        {
            var scenery = battleScenery;
            if (scenery == null) return;
            var dust = Picture(stage, AttackArt + "BattleDust", -150, -5, 1110, 625, FullArtwork, Color.clear);
            if (dust != null) dust.transform.SetSiblingIndex(scenery.transform.GetSiblingIndex() + 1);
            bool hasProjector = scenery.texture.name == "backdrop";
            var beam = hasProjector
                ? Picture(scenery.transform, AttackArt + "OpeningProjectorBeam", -408, 210, 525, 151, FullArtwork, Color.clear)
                : null;
            if (beam != null) beam.rectTransform.localScale = new Vector3(-1, 1, 1);

            RawImage bossLight = null;
            Color bossTint = Act switch
            {
                0 => new Color(.95f, .71f, .43f),
                1 => new Color(.70f, .83f, .94f),
                _ => new Color(1f, .54f, .39f)
            };
            if (BattleInAct == BattlesPerAct - 1)
            {
                var anchor = ActorPoint(enemyArt, new Vector2(325, 34), new Vector2(.5f, .5f));
                bossLight = Picture(scenery.transform, AttackArt + RoomLight, anchor.x + 24, anchor.y + 68,
                    490, 325, FullArtwork, Color.clear);
                if (bossLight != null)
                {
                    bossLight.gameObject.name = "Boss Spotlight";
                    bossLight.rectTransform.localEulerAngles = new Vector3(0, 0, -61);
                }
            }

            // The reel UVs refer to the original projection-room plate.
            var upperReel = hasProjector ? BuildReel(263, 324, 79, 119) : null;
            var lowerReel = hasProjector ? BuildReel(324, 461, 65, 104) : null;
            StartCoroutine(DriftBattle(scenery, dust, beam, upperReel, lowerReel,
                bossLight, bossTint, playerArt, enemyArt));

            ProjectorReel BuildReel(float pixelX, float pixelY, float width, float height)
            {
                const float artWidth = 1672, artHeight = 941;
                var uv = scenery.uvRect;
                float x = ((pixelX / artWidth - uv.x) / uv.width - .5f) * 1280;
                float y = (((1 - pixelY / artHeight) - uv.y) / uv.height - .5f) * 720;
                var reel = Rect(scenery.transform, "Projector Reel", x, y,
                    width * 1280 / (artWidth * uv.width), height * 720 / (artHeight * uv.height))
                    .gameObject.AddComponent<ProjectorReel>();
                reel.texture = scenery.texture;
                reel.color = scenery.color;
                reel.uvRect = new Rect((pixelX - width / 2) / artWidth, 1 - (pixelY + height / 2) / artHeight,
                    width / artWidth, height / artHeight);
                reel.raycastTarget = false;
                return reel;
            }
        }

        IEnumerator DriftBattle(RawImage scenery, RawImage dust, RawImage beam,
            ProjectorReel upperReel, ProjectorReel lowerReel, RawImage bossLight, Color bossTint,
            RawImage player, RawImage enemy)
        {
            var encounter = combat.Enemy.art;
            float amplitude = .35f * (encounter switch
            {
                "Enemies/IronFrame" or "Enemies/RewindMachine" or "D04" => .008f,
                "Enemies/PaperShadow" or "Actors/ScrappedReel" => .029f,
                _ => .018f
            });
            var coat = player != null ? player.gameObject.AddComponent<ActorFlex>() : null;
            var cloth = enemy != null ? enemy.gameObject.AddComponent<ActorFlex>() : null;
            if (cloth != null)
                cloth.style = encounter.Contains("Curtain") || encounter.Contains("Paper") || encounter.Contains("ScreenMaster") ? 1 : 2;
            float phase = 0;
            bool resting = false;
            bool hanging = encounter == "Enemies/CurtainGuard" || encounter == "Enemies/CurtainWinch";
            bool floating = encounter == "Enemies/PaperShadow" || encounter == "Actors/ScrappedReel";
            while (scenery != null && scenery.isActiveAndEnabled)
            {
                float breathe = Mathf.Sin(phase * 2f);
                float enemyBreathe = Mathf.Sin(phase * 2.6f + 1.15f);
                if (dust != null)
                {
                    dust.rectTransform.anchoredPosition = new Vector2(-150 + Mathf.Sin(phase * .4f) * 24, -5 + breathe * 3);
                    dust.color = quietFlash ? Color.clear : combat.InFinale
                        ? new Color(.87f, .57f, .38f, .24f + breathe * .03f)
                        : new Color(.80f, .76f, .69f, .14f + breathe * .02f);
                }
                if (beam != null)
                {
                    beam.color = quietFlash ? Color.clear : new Color(1f, .84f, .62f, combat.InFinale ? .12f : .07f);
                    beam.rectTransform.localEulerAngles = new Vector3(0, 0, 13 + Mathf.Sin(phase * .64f) * 2.5f);
                }
                if (bossLight != null)
                {
                    var light = combat.InFinale ? new Color(1f, .45f, .31f) : bossTint;
                    light.a = quietFlash ? .12f : (combat.InFinale ? .39f : .27f) + breathe * .025f;
                    bossLight.color = light;
                }
                upperReel?.SetPhase(phase * 1.4f);
                lowerReel?.SetPhase(-phase * 1.7f);
                bool idle = !busy && !quietMotion;
                coat?.SetIdle(idle ? phase : 0);
                cloth?.SetIdle(idle ? phase : 0);
                if ((idle || resting) && player != null && combat.Health > 0)
                    player.rectTransform.localScale = idle ? new Vector3(1, 1 + breathe * .011f, 1) : Vector3.one;
                if ((idle || resting) && enemy != null && combat.EnemyHealth > 0)
                {
                    enemy.rectTransform.localScale = idle
                        ? new Vector3(1 - enemyBreathe * amplitude * .35f, 1 + enemyBreathe * amplitude, 1) : Vector3.one;
                    float sway = hanging ? 1.35f : floating ? 2.2f : .3f;
                    enemy.rectTransform.localEulerAngles = new Vector3(0, 0, idle ? enemyBreathe * sway : 0);
                }
                resting = idle;
                if (!quietMotion && inspection == null) phase += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        void CueBossArrival()
        {
            TurnCue("首领 · " + combat.Enemy.name, Brass);
            if (quietFlash) return;
            var point = ActorPoint(enemyArt, new Vector2(325, 34), new Vector2(.5f, .5f));
            StartCoroutine(Exposure("OpeningProjectorBeam", point + new Vector2(-80, 92),
                new Vector2(495, 225), -40, new Color(1f, .76f, .51f), .70f, .94f, 1.04f));
        }

        void CueEnemyWindup(int strike)
        {
            if (enemyArt == null || quietFlash) return;
            var point = ActorPoint(enemyArt, new Vector2(325, 34), new Vector2(.5f, .54f));
            var gold = new Color(1f, .71f, .40f);
            switch (combat.Enemy.art)
            {
                case "Enemies/RewindMachine" when combat.Intent.name == "双轮碾压":
                    var offset = new Vector2(31, 6);
                    StartCoroutine(Exposure("BattleCueRing", point + offset, Vector2.one * 86, 18, gold, .22f, .66f, 1.15f));
                    StartCoroutine(Exposure("BattleCueRing", point - offset, Vector2.one * 83, -21, gold, .22f, .66f, 1.15f));
                    break;
                case "Enemies/TakeupReel" when combat.Intent.name is "起卷" or "连续收卷":
                    StartCoroutine(Exposure("FilmWhip", point + new Vector2(-strike * 35, 8),
                        new Vector2(226, 111), 21 - strike * 36, gold, .23f, .70f, 1.09f));
                    break;
                case "D04":
                    StartCoroutine(Exposure("StatusFocus", point, Vector2.one * 139, 0, gold, .21f, 1.38f, .58f));
                    break;
                case "Enemies/PaperShadow" when !quietMotion:
                    var pose = enemyArt.rectTransform;
                    var echo = Picture(stage, combat.Enemy.art, pose.anchoredPosition.x - 32, pose.anchoredPosition.y + 9,
                        pose.sizeDelta.x, pose.sizeDelta.y, enemyArt.uvRect, new Color(.64f, .73f, .91f, .35f));
                    StartCoroutine(FadeEnemyEcho(echo));
                    break;
            }
        }

        IEnumerator FadeEnemyEcho(RawImage echo)
        {
            if (echo == null) yield break;
            var tint = echo.color;
            for (float elapsed = 0; elapsed < .23f && echo != null && echo.isActiveAndEnabled;
                elapsed += Time.unscaledDeltaTime * tempo)
            {
                tint.a = .35f * (1 - elapsed / .23f);
                echo.color = tint;
                echo.rectTransform.anchoredPosition += Vector2.left * (140 * Time.unscaledDeltaTime * tempo);
                yield return null;
            }
            if (echo != null) Destroy(echo.gameObject);
        }

        void CueEnemyStance(int block, int addedStrength, int suppression)
        {
            if (block > 0 && enemyArt != null && !quietMotion) StartCoroutine(BraceEnemy(enemyArt));
            if (quietFlash) return;
            var point = ActorPoint(enemyArt, new Vector2(325, 34), new Vector2(.5f, .48f));
            if (suppression > 0)
                StartCoroutine(Exposure("StatusFocus", ActorPoint(playerArt, new Vector2(-345, 34), new Vector2(.5f, .53f)),
                    Vector2.one * 148, 0, new Color(1f, .65f, .44f), .29f, 1.44f, .57f));
            string key = combat.Enemy.art switch
            {
                "Enemies/PaperShadow" or "Enemies/GlassDouble" => "StatusFilmScars",
                "Enemies/CurtainGuard" or "Enemies/CurtainWinch" => "CurtainWhip",
                "Enemies/ScreenMaster" or "Enemies/RewindMachine" => "RelicSeal",
                _ => "StatusFocus"
            };
            bool isCurtain = key == "CurtainWhip";
            var size = isCurtain ? new Vector2(210, 105) : new Vector2(142, 142);
            var tint = addedStrength > 0 || suppression > 0 ? new Color(1f, .79f, .55f) : new Color(.77f, .90f, 1f);
            StartCoroutine(Exposure(key, point, size, isCurtain ? -8 : 0, tint, .30f, .74f, 1.10f));
        }

        IEnumerator BraceEnemy(RawImage actor)
        {
            const float duration = .25f;
            for (float elapsed = 0; elapsed < duration && actor != null && actor.isActiveAndEnabled;
                elapsed += Time.unscaledDeltaTime * tempo)
            {
                float brace = Mathf.Sin(elapsed / duration * Mathf.PI);
                actor.rectTransform.localScale = new Vector3(1 + brace * .028f, 1 - brace * .065f, 1);
                yield return null;
            }
            if (actor != null) actor.rectTransform.localScale = Vector3.one;
        }

        void CueEnemyFinale()
        {
            PlayCue("Finale", .85f, .20f, duck: true);
            statusText.text = "银幕总管进入终幕";
            TurnCue("银幕总管 · 终幕", Brass);
            turnCue.anchoredPosition = new Vector2(0, 242);
            if (quietFlash) return;
            var point = ActorPoint(enemyArt, new Vector2(325, 34), new Vector2(.5f, .54f));
            StartCoroutine(Exposure("RelicSeal", point, new Vector2(234, 234), 0,
                new Color(1f, .72f, .44f), .62f, .68f, 1.34f));
            StartCoroutine(Exposure("CurtainWhip", point + new Vector2(0, 31), new Vector2(410, 166), -8,
                new Color(.94f, .64f, .48f), .52f, .84f, 1.26f));
        }

        IEnumerator PresentFightEnd(bool won)
        {
            PlayCue(won ? "Reward" : "Defeat", .79f, duck: true);
            busy = true;
            var actor = won ? enemyArt : playerArt;
            if (actor != null)
            {
                var pose = actor.rectTransform;
                var home = pose.anchoredPosition;
                var original = actor.color;
                bool boss = won && BattleInAct == BattlesPerAct - 1;
                bool machine = combat.Enemy.art is "Enemies/RewindMachine" or "Enemies/TakeupReel" or "Enemies/IronFrame" or "D04";
                float duration = boss || !won ? .55f : .38f;
                Image shade = null;
                if (!quietFlash && (boss || !won))
                {
                    shade = Panel(stage, "Stage Darkening", 0, -38, 1280, 644, Color.clear);
                    shade.raycastTarget = false;
                    shade.transform.SetSiblingIndex(pose.GetSiblingIndex() + 1);
                }
                if (!quietFlash)
                {
                    var point = ActorPoint(actor, home, new Vector2(.5f, .48f));
                    StartCoroutine(Exposure("StageFragments", point, Vector2.one * (boss ? 330 : 248), 0,
                        won ? new Color(1f, .87f, .69f) : new Color(.80f, .83f, .90f), duration, .65f, 1.37f));
                }
                for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime * tempo)
                {
                    if (actor == null || !actor.isActiveAndEnabled) yield break;
                    float t = elapsed / duration;
                    if (!quietMotion)
                    {
                        pose.anchoredPosition = home + new Vector2(won ? 14 : -16, boss ? -33 : -20) * (t * t);
                        float lean = won ? (machine ? -2 : -6) : 12;
                        pose.localEulerAngles = new Vector3(0, 0, lean * t);
                    }
                    var color = original;
                    color.a *= 1 - Mathf.SmoothStep(0, 1, t);
                    actor.color = color;
                    if (shade != null) shade.color = new Color(0, 0, 0, Mathf.SmoothStep(0, .68f, t));
                    yield return null;
                }
            }
            FinishFight(won);
        }
    }
}
