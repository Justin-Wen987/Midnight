using System;
using System.Collections.Generic;
using System.Linq;

namespace Midnight
{
    [Serializable] public class Card
    {
        public string id, name, type, rarity, effect, theme;
        public int cost, amount, block, shotBonus, expose;
        public int burnBonus, pierceBonus, discardBlock;
        public int upgradeCost, upgradeAmount, upgradeBlock, upgradeShot, upgradeExpose;
        public bool upgraded;
        public int guardBonus, afterDiscardBonus, lastBonus, vsArmorBonus;
        public int ignite, drawExtra, nextBlock, nextEnergy, discardDraw, exhaust;
        public string Rarity => rarity == "基础" ? "普通" : rarity == "诅咒" ? "特殊" : rarity;
        public bool ExhaustsOnPlay => effect == "sight" || exhaust > 0;

        public Card Upgrade()
        {
            var card = (Card)MemberwiseClone();
            card.upgraded = true;
            card.name += "＋";
            card.cost += upgradeCost;
            card.amount += upgradeAmount;
            card.block += upgradeBlock;
            card.shotBonus += upgradeShot;
            card.expose += upgradeExpose;
            return card;
        }
    }
    [Serializable] public class CardPool { public Card[] cards; }
    [Serializable] public class Encounter
    {
        public string name, art;
        public int health;
        public bool randomMoves;
        public EnemyMove[] moves, finale;
        public int finaleAt;
    }
    [Serializable] public class EnemyMove
    {
        public string name;
        public int damage, hits, block, strength, suppression, firstTurn, cooldown;
        public bool noRepeat;
    }
    [Serializable] public class EncounterList { public Encounter[] encounters; }
    public sealed class CardPack
    {
        public readonly Card[] Candidates;
        public bool Claimed { get; private set; }

        public CardPack(IEnumerable<Card> candidates, bool claimed = false)
        {
            Candidates = candidates.ToArray();
            Claimed = claimed;
        }

        public bool Claim(Card card)
        {
            if (Claimed || !Candidates.Contains(card)) return false;
            Claimed = true;
            return true;
        }
    }

    public sealed class ShopStock
    {
        readonly bool[] used = new bool[6];
        public int Remaining { get; private set; } = 3;

        public ShopStock() { }

        public ShopStock(bool[] used, int remaining)
        {
            this.used = used;
            Remaining = remaining;
        }

        public bool Used(int option) => used[option];
        public bool Available(int option) => Remaining > 0 && !Used(option);
        public bool ReservePack(int option) => Used(option) || Spend(option);

        public bool Spend(int option, bool bonusTrade = true)
        {
            if (!Available(option)) return false;
            used[option] = true;
            Remaining += option == 5 && bonusTrade ? 1 : -1;
            return true;
        }
    }

    [Flags] public enum Relic { None = 0, TicketClip = 1, Apron = 2, SpareTicket = 4, Medkit = 8, OpeningBell = 16, PiercingCase = 32, Sandbag = 64 }

    public enum Shell { Normal, Fire, Pierce }

    public sealed class Combat
    {
        public const int Capacity = 6;
        public const int HandLimit = 10;
        public readonly List<Card> Hand = new List<Card>();
        public readonly List<Card> DrawPile;
        public readonly List<Card> Discard = new List<Card>();
        public readonly List<Card> Exhausted = new List<Card>();
        public readonly List<Shell> Ammo = Enumerable.Repeat(Shell.Normal, Capacity).ToList();
        public int Health = 48, EnemyHealth = 22, Energy = 3, Turn = 1, Block, EnemyBlock, Burn;
        public int EnergyAtTurnStart { get; private set; }
        public bool ChoosingDiscard, Sight;
        bool discardedThisTurn;
        int carriedBlock, carriedEnergy;
        public int EnemyStrength, Suppression, Vulnerable;
        int moveIndex = -1;
        int finaleTurn;
        readonly int[] lastMoveTurns;
        readonly Random random;
        readonly int seed;
        int randomCalls;
        readonly Relic relics;
        bool sandbagUsed;
        public readonly Encounter Enemy;
        public bool InFinale => finaleTurn > 0;
        public EnemyMove Intent => InFinale ? Enemy.finale[(Turn - finaleTurn) % Enemy.finale.Length] : Enemy.moves[moveIndex];
        public int IntentDamage => Intent.damage > 0 ? Intent.damage + EnemyStrength + Intent.strength : 0;

        public Combat(IEnumerable<Card> deck, int seed, Encounter enemy = null, int health = 48, Relic relic = Relic.None)
        {
            Enemy = enemy ?? new Encounter
            {
                name = "散胶片", health = 22,
                moves = new[] { new EnemyMove { name = "甩片", damage = 5, hits = 1 }, new EnemyMove { name = "擦击", damage = 4, hits = 1 }, new EnemyMove { name = "抽打", damage = 8, hits = 1 } }
            };
            EnemyHealth = Enemy.health;
            Health = health;
            relics = relic;
            if (relic.HasFlag(Relic.PiercingCase)) Ammo[0] = Shell.Pierce;
            random = new Random(seed);
            this.seed = seed;
            lastMoveTurns = new int[Enemy.moves.Length];
            SelectIntent();
            DrawPile = deck.ToList();
            Shuffle();
            Draw(relic.HasFlag(Relic.TicketClip) ? 6 : 5);
            Block = relic.HasFlag(Relic.Apron) ? 7 : 0;
            if (relic.HasFlag(Relic.SpareTicket)) Energy++;
            EnergyAtTurnStart = Energy;
        }

        void SelectIntent()
        {
            if (!Enemy.randomMoves)
            {
                moveIndex = (Turn - 1) % Enemy.moves.Length;
                return;
            }

            var eligible = Enumerable.Range(0, Enemy.moves.Length).Where(i =>
            {
                var move = Enemy.moves[i];
                return Turn >= move.firstTurn && (!move.noRepeat || i != moveIndex) &&
                    (lastMoveTurns[i] == 0 || Turn - lastMoveTurns[i] > move.cooldown);
            }).ToArray();
            moveIndex = eligible[NextRandom(eligible.Length)];
            lastMoveTurns[moveIndex] = Turn;
        }

        void Shuffle()
        {
            for (var i = DrawPile.Count - 1; i > 0; i--)
            {
                var j = NextRandom(i + 1);
                var item = DrawPile[i];
                DrawPile[i] = DrawPile[j];
                DrawPile[j] = item;
            }
        }

        int NextRandom(int exclusiveMax)
        {
            randomCalls++;
            return random.Next(exclusiveMax);
        }

        [Serializable]
        internal sealed class Snapshot
        {
            public int seed, randomCalls, moveIndex, finaleTurn;
            public int health, enemyHealth, energy, turn, block, enemyBlock, burn, enemyStrength, suppression, vulnerable;
            public bool choosingDiscard, sight, sandbagUsed, discardedThisTurn;
            public int carriedBlock, carriedEnergy, energyAtTurnStart;
            public int[] lastMoveTurns;
            public Card[] hand, draw, discard, exhausted;
            public Shell[] ammo;
        }

        internal Snapshot Capture() => new Snapshot
        {
            seed = seed, randomCalls = randomCalls, moveIndex = moveIndex, finaleTurn = finaleTurn,
            health = Health, enemyHealth = EnemyHealth, energy = Energy, turn = Turn, block = Block,
            enemyBlock = EnemyBlock, burn = Burn, enemyStrength = EnemyStrength, suppression = Suppression,
            vulnerable = Vulnerable, choosingDiscard = ChoosingDiscard, sight = Sight, sandbagUsed = sandbagUsed,
            discardedThisTurn = discardedThisTurn, carriedBlock = carriedBlock, carriedEnergy = carriedEnergy, energyAtTurnStart = EnergyAtTurnStart,
            lastMoveTurns = (int[])lastMoveTurns.Clone(), hand = Hand.ToArray(), draw = DrawPile.ToArray(),
            discard = Discard.ToArray(), exhausted = Exhausted.ToArray(), ammo = Ammo.ToArray()
        };

        internal Combat(Snapshot saved, Encounter enemy, Relic relic)
        {
            Enemy = enemy;
            relics = relic;
            seed = saved.seed;
            random = new Random(seed);
            randomCalls = saved.randomCalls;
            // Each bounded draw in combat consumes one sample, including one-choice intents.
            for (int i = 0; i < randomCalls; i++) random.Next();
            moveIndex = saved.moveIndex;
            finaleTurn = saved.finaleTurn;
            lastMoveTurns = (int[])saved.lastMoveTurns.Clone();
            Health = saved.health;
            EnemyHealth = saved.enemyHealth;
            Energy = saved.energy;
            EnergyAtTurnStart = saved.energyAtTurnStart > 0 ? saved.energyAtTurnStart :
                (saved.turn == 1 && relic.HasFlag(Relic.SpareTicket) ? 4 : 3);
            Turn = saved.turn;
            Block = saved.block;
            EnemyBlock = saved.enemyBlock;
            Burn = saved.burn;
            EnemyStrength = saved.enemyStrength;
            Suppression = saved.suppression;
            Vulnerable = saved.vulnerable;
            ChoosingDiscard = saved.choosingDiscard;
            Sight = saved.sight;
            sandbagUsed = saved.sandbagUsed;
            discardedThisTurn = saved.discardedThisTurn;
            carriedBlock = saved.carriedBlock;
            carriedEnergy = saved.carriedEnergy;
            DrawPile = saved.draw.ToList();
            Hand.AddRange(saved.hand.Take(HandLimit));
            DrawPile.AddRange(saved.hand.Skip(HandLimit).Reverse());
            Discard.AddRange(saved.discard);
            if (saved.exhausted != null) Exhausted.AddRange(saved.exhausted);
            Ammo.Clear();
            Ammo.AddRange(saved.ammo);
        }

        internal int Recycles { get; private set; }

        public void Draw(int amount)
        {
            while (amount-- > 0 && Hand.Count < HandLimit)
            {
                if (DrawPile.Count == 0)
                {
                    if (Discard.Count == 0) break;
                    DrawPile.AddRange(Discard);
                    Discard.Clear();
                    Shuffle();
                    Recycles++;
                }
                int top = DrawPile.Count - 1;
                Hand.Add(DrawPile[top]);
                DrawPile.RemoveAt(top);
            }
        }

        public bool CanPlay(Card card) => Health > 0 && EnemyHealth > 0 && (ChoosingDiscard || PlayBlockedReason(card) == null);

        public string PlayBlockedReason(Card card)
        {
            if (card.effect == "curse") return "此牌不可打出";
            if (Energy < card.cost) return "能量不足";
            if (card.effect == "shot" && Ammo.Count == 0) return "弹匣已空";
            if (LoadAmount(card) == 0) return card.effect == "reload" ? "弹匣已满" : "无空位或可替换的普通弹";
            return null;
        }

        public int LoadAmount(Card card)
        {
            int empty = Capacity - Ammo.Count;
            if (card.effect == "reload") return empty;
            if (card.effect == "fire" || card.effect == "pierce")
                return Math.Min(card.amount, empty + Ammo.Count(shell => shell == Shell.Normal));
            return -1;
        }

        public Card Play(int index)
        {
            var card = Hand[index];
            Hand.RemoveAt(index);
            if (ChoosingDiscard)
            {
                ChoosingDiscard = false;
                Block += card.discardBlock;
                discardedThisTurn = true;
                Draw(card.discardDraw);
                Discard.Add(card);
                if (!sandbagUsed && relics.HasFlag(Relic.Sandbag))
                {
                    Block += 5;
                    sandbagUsed = true;
                }
                return null;
            }

            Energy -= card.cost;
            carriedBlock += card.nextBlock;
            carriedEnergy += card.nextEnergy;
            Burn = Math.Min(6, Burn + card.ignite);
            Draw(card.drawExtra);
            Block += card.block;
            if (card.effect == "draw")
            {
                Draw(card.amount);
                ChoosingDiscard = Hand.Count > 0;
            }
            if (card.effect == "reload")
            {
                Ammo.InsertRange(0, Enumerable.Repeat(Shell.Normal, LoadAmount(card)));
            }
            if (card.effect == "fire" || card.effect == "pierce")
            {
                var shell = card.effect == "fire" ? Shell.Fire : Shell.Pierce;
                int amount = LoadAmount(card);
                int replacements = Math.Max(0, amount - (Capacity - Ammo.Count));
                for (int i = 0; i < replacements; i++)
                    Ammo.RemoveAt(Ammo.LastIndexOf(Shell.Normal));
                Ammo.InsertRange(0, Enumerable.Repeat(shell, amount));
            }
            if (card.effect == "sight") Sight = true;
            (card.ExhaustsOnPlay ? Exhausted : Discard).Add(card);
            return card;
        }

        public static string ShellName(Shell shell) => shell == Shell.Fire ? "燃烧弹" : shell == Shell.Pierce ? "穿甲弹" : "普通弹";
        public int Damage(Shell shell, int shotBonus = 0)
        {
            int opening = Turn == 1 && relics.HasFlag(Relic.OpeningBell) ? 1 : 0;
            int value = Math.Max(1, (shell == Shell.Normal ? 4 : 3) + (Sight ? 1 : 0) + shotBonus + opening - (Suppression > 0 ? 1 : 0));
            return Vulnerable > 0 ? value * 3 / 2 : value;
        }

        public (int lost, int blocked, int burn) Fire(Card shot = null, Shell? followUp = null)
        {
            var shell = followUp ?? Ammo[0];
            int bonus = ShotBonus(shot, shell, followUp.HasValue ? Ammo.Count == 0 : Ammo.Count == 1);
            if (!followUp.HasValue) Ammo.RemoveAt(0);
            var (lost, blocked) = ResolveHit(shell, bonus, EnemyBlock, EnemyHealth);
            EnemyBlock -= blocked;
            EnemyHealth -= lost;
            CheckFinale();
            var burn = !followUp.HasValue && shell == Shell.Fire && EnemyHealth > 0 ? Math.Min(2, 6 - Burn) : 0;
            Burn += burn;
            return (lost, blocked, burn);
        }

        int ShotBonus(Card card, Shell shell, bool last, int incomingBlock = 0) => card == null ? 0 : card.shotBonus +
            (Burn > 0 ? card.burnBonus : 0) + (shell == Shell.Pierce ? card.pierceBonus : 0) +
            (last ? card.lastBonus : 0) + (discardedThisTurn ? card.afterDiscardBonus : 0) +
            (Block + incomingBlock > 0 ? card.guardBonus : 0) + (EnemyBlock > 0 ? card.vsArmorBonus : 0);

        (int lost, int blocked) ResolveHit(Shell shell, int bonus, int block, int health)
        {
            int bypass = shell == Shell.Pierce ? 4 : 0;
            int hit = Damage(shell, bonus);
            int blocked = Math.Min(hit, Math.Max(0, block - bypass));
            return (Math.Min(health, hit - blocked), blocked);
        }

        public string DescribeAimedShot(Card card)
        {
            return DescribeShot(card, Damage(Ammo[0], ShotBonus(card, Ammo[0], Ammo.Count == 1, card.block)));
        }

        static string DescribeShot(Card card, int damage) =>
            $"消耗 1 发子弹。\n造成 {damage} 点伤害" + (card.amount > 1 ? $" {card.amount} 次。" : "。") +
            (card.expose > 0 ? $"\n施加 {card.expose} 层易伤。" : "") +
            (card.block > 0 ? $"\n获得 {card.block} 格挡。" : "");

        void CheckFinale()
        {
            if (!InFinale && Enemy.finaleAt > 0 && EnemyHealth > 0 && EnemyHealth <= Enemy.finaleAt)
                finaleTurn = Turn;
        }

        public void BeginEnemyTurn()
        {
            EnemyBlock = 0;
            Suppression = Math.Max(0, Suppression - 1);
            Vulnerable = Math.Max(0, Vulnerable - 1);
        }

        public void ApplyEnemyStatus()
        {
            EnemyStrength += Intent.strength;
            Suppression = Math.Max(Suppression, Intent.suppression);
        }

        public int TickBurn()
        {
            var lost = Math.Min(EnemyHealth, Burn);
            EnemyHealth -= lost;
            CheckFinale();
            Burn = Math.Max(0, Burn - 1);
            return lost;
        }

        public (int lost, int blocked) EnemyAttack()
        {
            int damage = Intent.damage + EnemyStrength;
            var blocked = Math.Min(Block, damage);
            Block -= blocked;
            var lost = Math.Min(Health, damage - blocked);
            Health -= lost;
            return (lost, blocked);
        }

        public void NextTurn()
        {
            Discard.AddRange(Hand);
            Hand.Clear();
            Turn++;
            SelectIntent();
            Block = carriedBlock;
            Energy = EnergyAtTurnStart = 3 + carriedEnergy;
            carriedBlock = carriedEnergy = 0;
            discardedThisTurn = false;
            Draw(5);
        }

        public string Describe(Card card, bool preview = true)
        {
            string detail = BaseDescription(card);
            if (card.effect == "shot" && card.amount == 1 && card.afterDiscardBonus > 0)
                detail = detail.Replace("子弹。\n造成", "子弹，造成");
            if (card.guardBonus > 0) detail += $"\n有格挡时每段 +{card.guardBonus}。";
            if (card.afterDiscardBonus > 0) detail += $"\n本回合主动弃牌：每段+{card.afterDiscardBonus}。";
            if (card.lastBonus > 0) detail += $"\n最后一发：每段 +{card.lastBonus}。";
            if (card.vsArmorBonus > 0) detail += $"\n敌有格挡：每段+{card.vsArmorBonus}。";
            if (card.ignite > 0) detail += $"\n施加 {card.ignite} 灼烧。";
            if (card.drawExtra > 0) detail += $"\n抽 {card.drawExtra} 张牌。";
            if (card.nextBlock > 0) detail += $"\n下回合格挡 +{card.nextBlock}。";
            if (card.nextEnergy > 0) detail += $"\n下回合能量 +{card.nextEnergy}。";
            if (card.discardDraw > 0 || card.discardBlock > 0)
            {
                detail += "\n主动弃此牌：";
                if (card.discardBlock > 0) detail += $"格挡 +{card.discardBlock}";
                if (card.discardBlock > 0 && card.discardDraw > 0) detail += "，";
                if (card.discardDraw > 0) detail += $"抽 {card.discardDraw} 张";
                detail += "。";
            }
            if (card.exhaust > 0) detail += "\n消耗。";
            return detail.TrimStart().Replace("。\n消耗。", "。消耗。");
        }

        static string BaseDescription(Card card)
        {
            switch (card.effect)
            {
                case "shot":
                    return DescribeShot(card, 4 + card.shotBonus) +
                        (card.burnBonus > 0 ? $"\n对燃烧目标伤害 +{card.burnBonus}。" : "") +
                        (card.pierceBonus > 0 ? $"\n使用穿甲弹时伤害 +{card.pierceBonus}。" : "");
                case "draw": return $"抽 {card.amount} 张牌，然后弃 1 张。" +
                    (card.block > 0 ? $"\n获得 {card.block} 格挡。" : "");
                case "reload": return "用普通弹填满空位。" +
                    (card.block > 0 ? $"获得 {card.block} 格挡。" : "");
                case "fire":
                case "pierce": var shellName = card.effect == "fire" ? "燃烧弹" : "穿甲弹";
                    return $"装入 {card.amount} 发{shellName}，可替换普通弹。" +
                        (card.block > 0 ? $"\n获得 {card.block} 格挡。" : "");
                case "curse": return "无法打出。抽到时占用一个手牌位置。";
                case "sight": return "本场战斗每发子弹的直接伤害 +1。\n消耗。";
                default: return card.block > 0 ? $"获得 {card.block} 格挡。" : "";
            }
        }
    }
}
