using System;
using System.Collections.Generic;
using System.Linq;

namespace Midnight
{
    public static class ScreeningRewards
    {
        static IEnumerable<Card> Catalog(IEnumerable<Card> cards) =>
            cards.Where(card => !card.id.StartsWith("B", StringComparison.Ordinal) && card.effect != "curse" && card.type != "事件");

        public static Card[] Opening(Card[] cards, Random random)
        {
            var pool = Catalog(cards).Where(card => card.Rarity != "稀有").ToList();
            var selected = new List<Card>(6);
            Take(card => card.type == "射击");
            Take(card => card.type == "防护");
            Take(card => card.effect == "fire");
            Take(card => card.effect == "pierce");
            Take(card => card.effect is "draw" or "reload");
            selected.AddRange(pool.OrderBy(_ => random.Next()).Take(6 - selected.Count));
            return selected.OrderBy(_ => random.Next()).ToArray();

            void Take(Func<Card, bool> filter)
            {
                var candidates = pool.Where(filter).ToArray();
                if (candidates.Length == 0) return;
                var card = candidates[random.Next(candidates.Length)];
                selected.Add(card);
                pool.Remove(card);
            }
        }

        public static CardPack Battle(Card[] cards, IEnumerable<Card> deck, int act, int fight, Random random)
        {
            bool boss = fight == 3;
            var pool = Catalog(cards).Where(card => !boss || card.Rarity == "稀有").ToList();
            var themes = EstablishedThemes(deck, Catalog(cards));
            var selected = new List<Card>(3);
            Take(pool.Where(card => card.type == "射击"));
            Take(pool.Where(card => card.type != "射击"));
            Take(themes.Count > 0 && random.Next(3) != 0
                ? pool.Where(card => themes.Contains(card.theme)) : pool);
            return new CardPack(selected.OrderBy(_ => random.Next()));

            void Take(IEnumerable<Card> candidates)
            {
                var options = candidates.ToArray();
                var card = Pick(options.Length == 0 ? pool : options, act, fight == 2, random);
                pool.Remove(card);
                selected.Add(card);
            }
        }

        public static CardPack[] Shop(Card[] cards, IEnumerable<Card> deck, int act, Random random)
        {
            var pool = Catalog(cards).ToList();
            var themes = EstablishedThemes(deck, Catalog(cards));
            var supply = new List<Card>(3);
            var refined = new List<Card>(3);
            Take(supply, pool.Where(card => themes.Contains(card.theme)));
            Take(supply, pool.Where(card => card.type == "射击"));
            Take(supply, pool.Where(card => card.type != "射击"));
            Take(refined, pool.Where(card => themes.Contains(card.theme)));
            Take(refined, pool.Where(card => card.type == "射击"));
            Take(refined, pool.Where(card => card.type != "射击"));
            return new[] { new CardPack(supply), new CardPack(refined.Select(card => card.Upgrade())) };

            void Take(List<Card> target, IEnumerable<Card> candidates)
            {
                var options = candidates.ToArray();
                var card = Pick(options.Length == 0 ? pool : options, act, false, random);
                pool.Remove(card);
                target.Add(card);
            }
        }

        static HashSet<string> EstablishedThemes(IEnumerable<Card> deck, IEnumerable<Card> pool)
        {
            var themeById = pool.Where(card => !string.IsNullOrEmpty(card.theme))
                .ToDictionary(card => card.id, card => card.theme);
            return new HashSet<string>(Catalog(deck)
                .Select(card => !string.IsNullOrEmpty(card.theme) ? card.theme :
                    themeById.TryGetValue(card.id, out string theme) ? theme : null)
                .Where(theme => theme != null).GroupBy(theme => theme)
                .Where(group => group.Count() >= 2).Select(group => group.Key));
        }

        static Card Pick(IReadOnlyList<Card> cards, int act, bool elite, Random random)
        {
            int rare = 4 + act * 5 + (elite ? 5 : 0);
            int uncommon = 24 + act * 8 + (elite ? 5 : 0);
            var bands = cards.GroupBy(card => card.Rarity).ToArray();
            int Weight(string rarity) => rarity == "稀有" ? rare : rarity == "罕见" ? uncommon : 100 - rare - uncommon;
            int roll = random.Next(bands.Sum(band => Weight(band.Key)));
            foreach (var band in bands)
            {
                roll -= Weight(band.Key);
                if (roll < 0) return band.ElementAt(random.Next(band.Count()));
            }
            throw new InvalidOperationException("A reward requires at least one available card.");
        }
    }
}
