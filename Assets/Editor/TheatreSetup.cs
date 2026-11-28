using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Linq;

namespace Midnight
{
    public static class TheatreSetup
    {
        const string ScenePath = "Assets/Midnight.unity";

        [MenuItem("Midnight/创建入口并验证战斗")]
        public static void Verify()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Scene save failed");
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            var cards = JsonUtility.FromJson<CardPool>(Resources.Load<TextAsset>("Cards").text).cards;
            var combat = new Combat(Enumerable.Repeat(cards[0], 20), 42);
            Require(combat.Hand.Count == 5, "Opening hand");
            combat.Draw(15);
            Require(combat.Hand.Count == 10 && combat.DrawPile.Count == 10, "Hand overflow");
            combat.Ammo[0] = Shell.Fire;
            combat.EnemyBlock = 2;
            var first = combat.Fire();
            Require(first.lost == 1 && first.blocked == 2 && first.burn == 2 && combat.EnemyHealth == 21, "First shot");
            var second = combat.Fire();
            Require(second.lost == 4 && combat.EnemyHealth == 17, "Second shot");
            Require(combat.TickBurn() == 2 && combat.EnemyHealth == 15, "Delayed damage");
            combat.Ammo[0] = Shell.Pierce;
            combat.EnemyBlock = 6;
            var piercing = combat.Fire();
            Require(piercing.lost == 1 && piercing.blocked == 2 && combat.EnemyBlock == 4, "Piercing");
            Require(Resources.Load<Texture2D>("comic") != null, "Comic asset");
            var doubleTap = cards.Single(card => card.id == "C01");
            combat.Ammo.Clear();
            combat.Ammo.AddRange(new[] { Shell.Normal, Shell.Normal });
            Require(combat.Describe(doubleTap).Contains("4 点伤害 2 次"), "Same-shell card text");
            combat.Ammo[0] = Shell.Fire;
            combat.EnemyBlock = 0;
            Require(combat.Describe(doubleTap).Contains("4 点伤害 2 次") && combat.DescribeAimedShot(doubleTap).Contains("3 点伤害 2 次"),
                "Untargeted rules preserve base damage and aiming uses the loaded shell");
            var load = cards.Single(card => card.id == "F01");
            Require(combat.Describe(load, false) == combat.Describe(load) && combat.LoadAmount(load) == 3, "Load prose stays fixed while availability is separate");
            combat.Ammo.Clear();
            Require(combat.Describe(doubleTap).Contains("4 点伤害 2 次") && !combat.CanPlay(doubleTap), "Empty magazine preserves card prose and prevents firing");
            var piercingLoad = cards.Single(card => card.id == "P01");
            var loadCombat = new Combat(new[] { piercingLoad }, 13);
            loadCombat.Ammo[0] = Shell.Fire;
            Require(loadCombat.CanPlay(piercingLoad) && loadCombat.LoadAmount(piercingLoad) == 2, "Full magazine allows special replacement");
            loadCombat.Play(0);
            Require(loadCombat.Ammo.SequenceEqual(new[] { Shell.Pierce, Shell.Pierce, Shell.Fire, Shell.Normal, Shell.Normal, Shell.Normal }), "Special replacement preserves existing special rounds");
            var normalLoad = cards.Single(card => card.id == "B04");
            loadCombat.Hand.Add(normalLoad);
            Require(!loadCombat.CanPlay(normalLoad), "Full magazine rejects normal loading");
            loadCombat.Fire();
            loadCombat.Play(0);
            Require(loadCombat.Ammo.SequenceEqual(new[] { Shell.Normal, Shell.Pierce, Shell.Fire, Shell.Normal, Shell.Normal, Shell.Normal }), "Normal loading fills vacancies and preserves special rounds");
            loadCombat.Ammo.Clear();
            loadCombat.Ammo.AddRange(Enumerable.Repeat(Shell.Fire, Combat.Capacity));
            Require(!loadCombat.CanPlay(piercingLoad), "Special rounds cannot replace other special rounds");
            loadCombat.Fire();
            loadCombat.Hand.Add(piercingLoad);
            Require(loadCombat.LoadAmount(piercingLoad) == 1, "One open slot in a special magazine loads one round");
            loadCombat.Play(0);
            Require(loadCombat.Ammo[0] == Shell.Pierce && loadCombat.Ammo.Count(shell => shell == Shell.Fire) == 5, "Partial special load preserves existing rounds");
            var encounters = JsonUtility.FromJson<EncounterList>(Resources.Load<TextAsset>("Encounters").text).encounters;
            Require(encounters.Length == 18, "Three acts with six encounter candidates each");
            var nextFight = new Combat(cards, 13, encounters[3], 29);
            Require(nextFight.Health == 29 && nextFight.EnemyHealth == 62 && nextFight.Intent.block == 5, "Health carryover and boss opening");
            Require(nextFight.Hand.Count + nextFight.DrawPile.Count == cards.Length && nextFight.Ammo.All(shell => shell == Shell.Normal), "Deck persists and combat ammo resets");
            nextFight.NextTurn();
            Require(nextFight.Intent.hits == 2 && nextFight.EnemyAttack().lost == 6 && nextFight.EnemyAttack().lost == 6, "Boss resolves two separate hits");
            nextFight.EnemyBlock = 5;
            nextFight.Block = 6;
            nextFight.NextTurn();
            Require(nextFight.EnemyBlock == 5 && nextFight.Block == 0, "Only the starting side loses block");
            nextFight.Block = 6;
            nextFight.BeginEnemyTurn();
            Require(nextFight.EnemyBlock == 0 && nextFight.Block == 6, "Enemy loses leftover block before enemy action");
            Require(encounters.All(enemy => enemy.moves.All(move => !string.IsNullOrEmpty(move.name) &&
                (move.block > 0 || move.strength > 0 || move.suppression > 0 || (move.damage > 0 && move.hits > 0)))), "Each scheduled enemy move has a visible effect");
            Require(encounters[1].moves.Any(move => move.block > 0 && move.damage > 0), "Guard telegraphs both effects");
            for (int seed = 0; seed < 32; seed++)
            {
                var patrol = new Combat(cards, seed, encounters[0]);
                string previous = "";
                int lastWindup = -99;
                for (int round = 1; round <= 20; round++, patrol.NextTurn())
                {
                    var move = patrol.Intent;
                    Require(move.name != previous, "Patrol never repeats a move");
                    Require(ReferenceEquals(move, patrol.Intent), "Intent is cached throughout the turn");
                    if (move.name == "抽打")
                    {
                        Require(round >= 2 && round - lastWindup > 2, "Patrol respects opening and cooldown");
                        lastWindup = round;
                    }
                    previous = move.name;
                }
            }
            var statusFight = new Combat(cards, 2, encounters[3]);
            statusFight.NextTurn();
            statusFight.NextTurn();
            statusFight.NextTurn();
            statusFight.ApplyEnemyStatus();
            Require(statusFight.EnemyStrength == 1 && statusFight.Damage(Shell.Normal) == 3, "Combined status applies to both targets");
            statusFight.NextTurn();
            Require(statusFight.Damage(Shell.Normal) == 3, "Suppression survives to the next player turn");
            statusFight.BeginEnemyTurn();
            Require(statusFight.Damage(Shell.Normal) == 4 && statusFight.EnemyStrength == 1, "Only suppression expires");
            var single = cards.Single(card => card.id == "B01");
            var upgraded = single.Upgrade();
            var upgradeFight = new Combat(new[] { single, upgraded }, 2);
            Require(single.name == "单点" && upgraded.name == "单点＋" && upgraded.shotBonus == 2, "Only the chosen card is upgraded");
            Require(upgradeFight.Describe(upgraded).Contains("造成 6 点伤害") && upgradeFight.Fire(upgraded).lost == 6, "Upgrade preview equals combat");
            var cover = cards.Single(card => card.id == "B02").Upgrade();
            var guardFight = new Combat(new[] { cover }, 2);
            guardFight.Play(0);
            Require(guardFight.Block == 8, "Upgraded block enters combat");
            var burst = new Combat(new[] { doubleTap }, 8);
            burst.Ammo.Clear();
            burst.Ammo.Add(Shell.Fire);
            Require(burst.CanPlay(doubleTap), "One round is sufficient for a two-hit card");
            var ammo = burst.Ammo[0];
            burst.Play(0);
            var hitOne = burst.Fire(doubleTap);
            var hitTwo = burst.Fire(doubleTap, ammo);
            Require(hitOne.lost == 3 && hitTwo.lost == 3 && burst.Ammo.Count == 0 && burst.Burn == 2,
                "One special shell applies two hits and one burn effect");
            var stock = new ShopStock();
            Require(stock.Spend(0) && !stock.Spend(0) && stock.Remaining == 2, "Shop service is single use");
            Require(stock.Spend(5) && stock.Remaining == 3, "Curse uses one choice and grants two");
            Require(stock.Spend(1) && stock.Spend(2) && stock.Spend(3) && !stock.Spend(4), "Shop enforces quota");
            var curse = cards.Single(card => card.effect == "curse");
            var ticketBattle = new Combat(cards, 3, encounters[2], 29, Relic.TicketClip);
            var apronBattle = new Combat(cards, 3, encounters[3], 29, Relic.Apron);
            Require(ticketBattle.Hand.Count == 6 && apronBattle.Block == 7 && !apronBattle.CanPlay(curse),
                "Relics initialize combat and curse cannot be played");
            var aimFight = new Combat(new[] { doubleTap }, 9);
            aimFight.EnemyBlock = 2;
            Require(aimFight.DescribeAimedShot(doubleTap).Contains("4 点伤害 2 次") && aimFight.EnemyBlock == 2 &&
                aimFight.EnemyHealth == 22 && aimFight.Ammo.Count == 6, "Aimed damage ignores block and does not mutate combat");
            aimFight.Sight = true;
            aimFight.Suppression = 1;
            Require(aimFight.DescribeAimedShot(doubleTap).Contains("4 点伤害 2 次"), "Sight and suppression offset in the targeted preview");
            var aimedFirst = aimFight.Fire(doubleTap);
            var aimedSecond = aimFight.Fire(doubleTap, Shell.Normal);
            Require(aimedFirst.lost == 2 && aimedSecond.lost == 4, "Block is consumed by actual hits only");
            var pack = new CardPack(cards.Take(3));
            var opened = pack.Candidates.ToArray();
            Require(pack.Candidates.SequenceEqual(opened) && !pack.Claimed, "Viewing an unopened pack does not consume it");
            Require(!pack.Claim(cards[4]) && pack.Claim(opened[0]) && !pack.Claim(opened[1]), "Reward pack only accepts a single listed card");
            var reserve = new ShopStock();
            Require(reserve.ReservePack(0) && reserve.Remaining == 2 && reserve.ReservePack(0) && reserve.Remaining == 2,
                "Opening a pack charges once across repeated views");
            Require(reserve.Available(2), "Upgrade is still unspent before selecting a card");
            var secondAct = new Combat(cards, 4, encounters[4], 35, Relic.TicketClip | Relic.SpareTicket);
            Require(secondAct.Health == 35 && secondAct.Hand.Count == 6 && secondAct.Energy == 4,
                "Act transition accepts surviving health and stacked relics");
            var mark = cards.Single(card => card.id == "C12");
            aimFight.Vulnerable = 2;
            Require(mark.Upgrade().expose == 3 && aimFight.DescribeAimedShot(doubleTap).Contains("6 点伤害 2 次"),
                "Vulnerability affects aimed damage without dividing hits");
            aimFight.BeginEnemyTurn();
            Require(aimFight.Vulnerable == 1, "Vulnerability ticks once per enemy turn");
            var final = new Combat(cards, 8, encounters[11], 34, Relic.TicketClip | Relic.Apron);
            final.EnemyHealth = 48;
            final.Fire();
            Require(final.InFinale && final.Intent.name == "收束", "Crossing the final boss threshold updates its intent");
            final.NextTurn();
            Require(final.Intent.name == "终幕齐落" && final.Intent.hits == 3, "Finale advances through its own moves");
            var defensiveShot = cards.Single(card => card.id == "C13");
            var mixing = new Combat(new[] { defensiveShot }, 3);
            mixing.Play(0);
            Require(mixing.Block == 4 && mixing.Describe(defensiveShot).Contains("获得 4 格挡"), "Hybrid shooting card previews and applies block");
            var supplies = new Combat(cards, 9, relic: Relic.OpeningBell | Relic.PiercingCase);
            Require(supplies.Ammo[0] == Shell.Pierce && supplies.Damage(Shell.Pierce) == 4, "Piercing case and opening bell combine");
            supplies.NextTurn();
            Require(supplies.Damage(Shell.Pierce) == 3, "Opening bell expires after turn one");
            var discardBlockCard = cards.Single(card => card.id == "C28");
            var bag = new Combat(new[] { discardBlockCard, discardBlockCard }, 9, relic: Relic.Sandbag);
            bag.ChoosingDiscard = true;
            bag.Play(0);
            bag.ChoosingDiscard = true;
            bag.Play(0);
            Require(bag.Block == 5 + 2 * discardBlockCard.discardBlock, "Sandbag stacks with active discard cards only once per fight");
            VerifyCardPool(cards);
            Debug.Log("MIDNIGHT_VERIFIED: opening draw, hand cap, sequential damage, burn, pierce and comic asset");
        }

        public static void BuildDemo()
        {
            Verify();
            string output = Environment.GetEnvironmentVariable("MIDNIGHT_BUILD_PATH");
            if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("Build path is required");
            var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, output, BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("Midnight Windows build failed: " + report.summary.result);
        }

        static void VerifyCardPool(Card[] cards)
        {
            var characterCards = cards.Where(card => card.effect != "curse" && card.type != "事件").ToArray();
            Require(characterCards.Length == 90 && cards.Select(card => card.id).Distinct().Count() == cards.Length,
                "Exactly 90 unique playable character cards");
            foreach (var card in cards)
                Require(Resources.Load<Texture2D>(card.id) != null, $"Card artwork present for {card.id}");
            Require(characterCards.All(card => !card.Upgrade().name.Equals(card.name) && card.Upgrade().cost >= 0),
                "Every character card has a legal upgrade");

            int matching = 0;
            var fireDeck = cards.Where(card => card.theme == "fire").Take(2).ToArray();
            Require(fireDeck.Length == 2, "Fire archetype coverage");
            for (int seed = 0; seed < 200; seed++)
            {
                var random = new System.Random(seed);
                var draft = ScreeningRewards.Opening(cards, random);
                Require(draft.Length == 6 && draft.Select(card => card.id).Distinct().Count() == 6 &&
                    draft.Any(card => card.effect == "fire") && draft.Any(card => card.effect == "pierce") &&
                    draft.Any(card => card.type == "防护") && draft.Any(card => card.type == "射击"),
                    "Opening draft guarantees a mix of options");
                var normal = ScreeningRewards.Battle(cards, fireDeck, 0, 0, random).Candidates;
                var boss = ScreeningRewards.Battle(cards, fireDeck, 1, 3, random).Candidates;
                Require(normal.Length == 3 && normal.Select(card => card.id).Distinct().Count() == 3 &&
                    normal.Any(card => card.type == "射击") && normal.Any(card => card.type != "射击"),
                    "Normal reward contains distinct attack and support options");
                Require(boss.Length == 3 && boss.All(card => card.Rarity == "稀有"),
                    "Boss reward contains three rare cards");
                if (normal.Any(card => card.theme == "fire")) matching++;
                var shop = ScreeningRewards.Shop(cards, fireDeck, 1, random);
                Require(shop[0].Candidates.Concat(shop[1].Candidates).Select(card => card.id).Distinct().Count() == 6 &&
                    shop[1].Candidates.All(card => card.upgraded), "Shop packs contain unique options with legal upgrades");
            }
            Require(matching >= 130, "A committed build reliably sees some matching rewards");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Midnight verification failed: " + message);
        }
    }
}
