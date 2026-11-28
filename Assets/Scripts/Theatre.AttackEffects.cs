using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    public sealed partial class Theatre
    {
        const float ShotTravel = .045f;
        const string AttackArt = "UI/Screening/";
        RectTransform playerImpactReadout, enemyImpactReadout;

        static Color ShellLight(Shell shell) => shell switch
        {
            Shell.Fire => new Color(1f, .56f, .34f),
            Shell.Pierce => new Color(.64f, .84f, 1f),
            _ => new Color(1f, .89f, .68f)
        };

        Vector2 ActorPoint(RawImage actor, Vector2 fallback, Vector2 uv)
        {
            if (actor == null) return fallback;
            var pose = actor.rectTransform;
            var local = Vector2.Scale(uv - Vector2.one * .5f, pose.rect.size);
            return stage.InverseTransformPoint(pose.TransformPoint(local));
        }

        void CueShot(Shell shell, Vector2 contact, RectTransform card)
        {
            PlayCue(shell == Shell.Fire ? "ShotFire" : shell == Shell.Pierce ? "ShotPierce" : "ShotNormal",
                .88f, -.22f, duck: true);
            var muzzle = ActorPoint(playerArt, new Vector2(-261, 109), new Vector2(.969f, .856f));
            var aim = (contact - muzzle).normalized;
            var tint = ShellLight(shell);
            if (playerArt != null && !quietMotion)
                StartCoroutine(RecoverActor(playerArt, -aim * 5 + Vector2.up, .13f, .019f, Color.white));

            if (quietFlash) return;
            float angle = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
            StartCoroutine(Exposure("MuzzleFlash", muzzle + aim * 18, new Vector2(72, 41), angle, tint, .095f));
            if (!quietMotion) StartCoroutine(ProjectileTrace(muzzle, contact, tint, angle, card));
        }

        IEnumerator ProjectileTrace(Vector2 muzzle, Vector2 contact, Color tint, float angle, RectTransform card)
        {
            var strip = Picture(stage, AttackArt + "CardFlightTrail", muzzle.x, muzzle.y, 1, 13,
                new Rect(.08f, .34f, .865f, .32f), tint);
            if (strip == null) yield break;
            strip.gameObject.name = "Attack Trace";
            strip.transform.SetSiblingIndex(card.GetSiblingIndex());
            strip.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
            const float tailTime = .065f;
            for (float elapsed = 0; elapsed < ShotTravel + tailTime && strip != null && strip.isActiveAndEnabled;
                elapsed += Time.unscaledDeltaTime * tempo)
            {
                float head = Mathf.Clamp01(elapsed / ShotTravel);
                float tail = Mathf.Clamp01((elapsed - .016f) / (ShotTravel + tailTime - .016f));
                var front = Vector2.Lerp(muzzle, contact, head);
                var back = Vector2.Lerp(muzzle, contact, tail);
                strip.rectTransform.anchoredPosition = (front + back) * .5f;
                strip.rectTransform.sizeDelta = new Vector2(Vector2.Distance(front, back), 13);
                tint.a = Mathf.Lerp(.97f, 0, tail);
                strip.color = tint;
                yield return null;
            }
            if (strip != null) Destroy(strip.gameObject);
        }

        IEnumerator EnemyStrike(int strike)
        {
            var attacker = enemyArt != null ? enemyArt.rectTransform : null;
            var home = attacker != null ? attacker.anchoredPosition : Vector2.zero;
            var motion = EnemyAttackMotion();
            float windup = motion.windup;
            float anticipation = windup * .62f;
            bool beam = motion.art == "OpeningProjectorBeam";
            PlayCue(beam ? "EnemyBeam" : "EnemySwipe", .75f, .32f);
            CueEnemyWindup(strike);
            bool winding = combat.Enemy.art == "Enemies/TakeupReel" && combat.Intent.name == "连续收卷";
            var lunge = new Vector2(-motion.reach - (winding ? strike * 17 : 0), beam ? 0 : 4);
            for (float elapsed = 0; elapsed < windup; elapsed += Time.unscaledDeltaTime * tempo)
            {
                if (attacker != null && !quietMotion)
                {
                    var drawnBack = home + new Vector2(motion.reach * .26f, beam ? 0 : -3);
                    attacker.anchoredPosition = elapsed < anticipation
                        ? Vector2.Lerp(home, drawnBack, Mathf.SmoothStep(0, 1, elapsed / anticipation))
                        : Vector2.Lerp(drawnBack, home + lunge, Mathf.InverseLerp(anticipation, windup, elapsed));
                }
                yield return null;
            }

            var hit = combat.EnemyAttack();
            Readout();
            var contact = ActorPoint(playerArt, new Vector2(-350, 34), new Vector2(.49f, .57f));
            if (!quietFlash && hit.lost + hit.blocked > 0)
            {
                var source = ActorPoint(enemyArt, home, new Vector2(.42f, .58f));
                var center = beam ? (source + contact) * .5f : contact + new Vector2(motion.width * .26f, 13);
                float angle = motion.angle;
                if (beam)
                {
                    var direction = source - contact;
                    angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 24;
                }
                float height = motion.art == "StatusFilmScars" ? motion.width : motion.width * (beam ? .18f : .63f);
                StartCoroutine(Exposure(motion.art, center, new Vector2(motion.width, height), angle,
                    motion.light, motion.recovery, .87f, 1.10f));
            }
            CueImpact(playerArt, contact, Vector2.left, hit.lost, hit.blocked, motion.light);
            Pop(-345, hit.lost, hit.blocked);
            if (enemyArt != null && !quietMotion)
            {
                attacker.anchoredPosition = home;
                yield return RecoverActor(enemyArt, lunge, motion.recovery, .024f, Color.white);
            }
            else yield return new WaitForSecondsRealtime(motion.recovery / tempo);
        }

        void CueImpact(RawImage actor, Vector2 point, Vector2 direction, int lost, int blocked, Color light)
        {
            if (lost == 0 && blocked == 0) return;
            bool wound = lost > 0;
            var steel = new Color(.66f, .86f, 1f);
            if (!quietFlash)
            {
                if (blocked > 0)
                    StartCoroutine(Exposure("GuardImpact", point - direction * (wound ? 15 : 9),
                        Vector2.one * (wound ? 69 : 97), 0, steel, .20f));
                if (wound)
                    StartCoroutine(Exposure(lost >= 6 ? "HeavyHit" : "DamageImpact", point,
                        lost <= 2 ? new Vector2(64, 39) : lost >= 6 ? new Vector2(192, 124) : new Vector2(125, 81),
                        direction.x < 0 ? 164 : -8, light, .175f));
            }

            if (actor == null || (quietMotion && quietFlash)) return;
            float push = wound ? Mathf.Clamp(lost * 1.25f, 2, 12) : 3;
            Color tint = quietFlash ? Color.white : wound ? new Color(1f, .76f, .66f) : steel;
            StartCoroutine(RecoverActor(actor, direction * push + Vector2.up * (wound ? 4 : 1),
                .145f, wound ? .029f : .017f, tint));
        }

        IEnumerator RecoverActor(RawImage actor, Vector2 offset, float duration, float hold, Color tint)
        {
            var pose = actor.rectTransform;
            var home = pose.anchoredPosition;
            var initial = actor.color;
            var anchored = actor.GetComponent<ActorFlex>();
            for (float elapsed = 0; elapsed < duration && actor != null && actor.isActiveAndEnabled;
                elapsed += Time.unscaledDeltaTime * tempo)
            {
                float t = Mathf.InverseLerp(hold, duration, elapsed);
                float weight = (1 - t) * (1 - t);
                if (!quietMotion)
                {
                    if (anchored != null) anchored.SetRecoil(offset * weight);
                    else pose.anchoredPosition = home + offset * weight;
                }
                if (!quietFlash && tint != Color.white) actor.color = Color.Lerp(initial, tint, weight);
                yield return null;
            }
            if (actor != null)
            {
                if (anchored != null) anchored.SetRecoil(Vector2.zero);
                pose.anchoredPosition = home;
                actor.color = initial;
            }
        }

        IEnumerator Exposure(string key, Vector2 point, Vector2 size, float angle, Color light, float duration,
            float fromScale = .82f, float toScale = 1.22f)
        {
            var sprite = Picture(stage, AttackArt + key, point.x, point.y, size.x, size.y,
                new Rect(0, 0, 1, 1), light);
            if (sprite == null) yield break;
            sprite.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
            for (float elapsed = 0; elapsed < duration && sprite != null && sprite.isActiveAndEnabled;
                elapsed += Time.unscaledDeltaTime * tempo)
            {
                float t = elapsed / duration;
                light.a = (1 - t) * (1 - t);
                sprite.color = light;
                if (!quietMotion)
                    sprite.rectTransform.localScale = Vector3.one * Mathf.Lerp(fromScale, toScale, 1 - (1 - t) * (1 - t));
                yield return null;
            }
            if (sprite != null) Destroy(sprite.gameObject);
        }

        void ShowImpactReadout(float x, int lost, int blocked)
        {
            ref var previous = ref (x > 0 ? ref enemyImpactReadout : ref playerImpactReadout);
            float lane = previous != null && previous.gameObject.activeInHierarchy && previous.anchoredPosition.y < 122 ? 136 : 70;
            var origin = new Vector2(x + (x > 0 ? 105 : -81), lane);
            var readout = Rect(stage, "Combat Impact Readout", origin.x, origin.y, 125, 65);
            previous = readout;
            if (lost > 0) Number($"-{lost}", 0, lost >= 6 ? 41 : lost <= 2 ? 26 : 34, new Color32(255, 163, 128, 255));
            if (blocked > 0)
                Number($"格挡 {blocked}", lost > 0 ? -28 : 0, 23, new Color32(172, 220, 249, 255));
            StartCoroutine(Rise());

            void Number(string value, float y, int size, Color tint)
            {
                var label = Label(readout, value, 0, y, 125, 46, size, tint);
                label.gameObject.name = "Combat Impact Number";
                label.fontStyle = FontStyle.Bold;
                OutlineText(label);
            }

            IEnumerator Rise()
            {
                var group = readout.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                const float duration = .53f;
                for (float elapsed = 0; elapsed < duration && readout != null && readout.gameObject.activeInHierarchy;
                    elapsed += Time.unscaledDeltaTime * tempo)
                {
                    float t = elapsed / duration;
                    if (!quietMotion)
                    {
                        readout.anchoredPosition = origin + Vector2.up * (29 * (1 - (1 - t) * (1 - t)));
                        readout.localScale = Vector3.one * Mathf.Lerp(1.20f, 1, Mathf.Clamp01(elapsed / .14f));
                    }
                    group.alpha = 1 - Mathf.InverseLerp(.53f, 1, t);
                    yield return null;
                }
                if (readout != null) Destroy(readout.gameObject);
            }
        }
    }
}
