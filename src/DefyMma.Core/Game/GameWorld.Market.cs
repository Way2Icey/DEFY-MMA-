using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>One promotion's offer to a fighter on the market.</summary>
    public sealed class Bid
    {
        public string PromotionId { get; set; } = "";
        public int Show { get; set; }
        public int Win { get; set; }
        public int Fights { get; set; }
        public int Week { get; set; }
    }

    /// <summary>
    /// A fighter whose deal is ending, or a free agent worth fighting over. Promotions bid until the
    /// deadline; then the fighter's agent picks the best offer.
    /// </summary>
    public sealed class MarketEntry
    {
        public string FighterId { get; set; } = "";
        /// <summary>The promotion whose contract is ending, or "" for a free agent.</summary>
        public string FromId { get; set; } = "";
        public int OpenedWeek { get; set; }
        public int DecideWeek { get; set; }
        public List<Bid> Bids { get; set; } = new List<Bid>();
    }

    /// <summary>
    /// The living market. Rival promotions bid for each other's fighters when deals end, chase the
    /// best free agents, and try to take yours. You can join any bidding war, or buy a fighter out
    /// of a running contract.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int FreeAgentWindowWeeks = 2;
        public List<MarketEntry> Market { get; } = new List<MarketEntry>();

        public MarketEntry? MarketFor(Fighter f) => Market.FirstOrDefault(m => m.FighterId == f.Id);

        // ------------------------------------------------------------------ rankings across the sport

        /// <summary>Everyone in a division, wherever they fight, best first.</summary>
        public List<Fighter> WorldRankings(WeightClass wc)
        {
            if (_worldRankWeek != Week) { _worldRankCache.Clear(); _worldRankWeek = Week; }
            if (_worldRankCache.TryGetValue(wc, out var hit)) return new List<Fighter>(hit);
            var list = Pros.Where(f => f.WeightClass == wc && f.Record.Wins + f.Record.Losses + f.Record.Draws >= 3
                             && IdleWeeks(f) < 78 && (ContractOf(f.Id) != null || (f.LastFightWeek >= 0 && Week - f.LastFightWeek < 52)))
                .OrderByDescending(RankScore).ToList();
            // A champion is never ranked below someone from their own promotion: they hold the belt over all of them.
            foreach (var p in Promotions)
            {
                if (!p.Champions.TryGetValue(wc, out var cid)) continue;
                int at = list.FindIndex(f => f.Id == cid);
                if (at < 0) continue;
                int first = list.FindIndex(f => ContractOf(f.Id)?.PromotionId == p.Id);
                if (first >= 0 && first < at) { var champ = list[at]; list.RemoveAt(at); list.Insert(first, champ); }
            }
            _worldRankCache[wc] = list;
            return new List<Fighter>(list);
        }

        /// <summary>
        /// Ranking score, built the way real rankings are: who you are (Elo, pulled toward the strength of
        /// recent opponents), what you've done lately (recent wins and losses, newest counting most, extra for
        /// beating someone better), the run you're on (win streaks climb, losing skids drop), an unbeaten
        /// record, and whether you're still active. A 6-0 prospect on a tear now passes a 4-4 veteran.
        /// </summary>
        public double RankScore(Fighter f)
        {
            var fights = f.Fights;
            var recent = fights.Skip(Math.Max(0, fights.Count - 6)).Select(x => FighterById(x.OpponentId)).Where(x => x != null).ToList();
            double score = recent.Count == 0 ? f.Elo : f.Elo * 0.7 + recent.Average(x => x!.Elo) * 0.3;

            double[] weight = { 1.0, 0.8, 0.6, 0.45, 0.3 };
            for (int i = 0; i < Math.Min(5, fights.Count); i++)
            {
                var pf = fights[fights.Count - 1 - i];
                if (pf.Result == "W")
                {
                    double over = 0;
                    var opp = FighterById(pf.OpponentId);
                    if (opp != null) over = Math.Max(0, Math.Min(30, (opp.Elo - f.Elo) * 0.1));
                    score += weight[i] * (22 + over + (pf.Statement ? 15 : 0));
                }
                else if (pf.Result == "L") score -= weight[i] * 26;
            }

            int streak = 0; char last = ' ';
            for (int i = fights.Count - 1; i >= 0; i--)
            {
                char r = fights[i].Result.Length > 0 ? fights[i].Result[0] : 'D';
                if (r == 'D') break;
                if (last == ' ') last = r; else if (r != last) break;
                streak++;
            }
            if (last == 'W') score += Math.Min(streak, 8) * 5;
            if (last == 'L' && streak >= 2) score -= (streak - 1) * 15;

            if (f.Record.Losses == 0 && f.Record.Wins >= 5) score += 15;
            if (IsChampion(f)) score += 25;

            int idle = IdleWeeks(f);
            if (idle > 26) score -= Math.Min(120, (idle - 26) * 2);
            return score;
        }

        /// <summary>Weeks since their last fight; a fighter who hasn't fought since the world began counts from week 0.</summary>
        public int IdleWeeks(Fighter f) => f.LastFightWeek < 0 ? Week : Week - f.LastFightWeek;

        /// <summary>World rank from 1, or 0 if unranked (outside the top 15).</summary>
        public int WorldRank(Fighter f)
        {
            int i = WorldRankings(f.WeightClass).IndexOf(f);
            return i >= 0 && i < 15 ? i + 1 : 0;
        }

        /// <summary>The best fighters in the world regardless of weight, by how far they stand above their division.</summary>
        public List<Fighter> PoundForPound(int count = 15)
        {
            var list = new List<(Fighter f, double score)>();
            foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
            {
                var r = WorldRankings(wc);
                if (r.Count < 5) continue;
                double mid = r.Take(15).Average(x => x.Elo);
                list.AddRange(r.Take(5).Select(f => (f, f.Elo - mid + f.Attributes.Overall * 4 + (IsChampion(f) ? 15 : 0))));
            }
            return list.OrderByDescending(x => x.score).Take(count).Select(x => x.f).ToList();
        }

        // ------------------------------------------------------------------ how agents compare offers

        /// <summary>How good an offer looks to a fighter, from the money and the promotion's name.</summary>
        public double Appeal(Fighter f, Promotion p, int show, int win)
        {
            double fame = f.Has(Trait.Mercenary) ? 1.15 - p.Reputation / 600.0 : 1.15 - p.Reputation / 300.0;
            double v = Agents.Value(show, win) / fame;
            var current = EmployerOf(f);
            if (current == p && f.Has(Trait.Loyal)) v *= 1.12;
            // How they feel about where they are now: bitter fighters want out, happy ones want to stay.
            if (current == p && p.IsPlayer) v *= 1 + (f.Persona.Morale - 60) / 300.0;
            // Contenders want to be where the best fights are.
            int wr = WorldRank(f);
            if (wr > 0 && wr <= 5) v *= 1 + (p.Reputation - 50) / 400.0;
            return v;
        }

        public Bid? BestRivalBid(MarketEntry m, Fighter f) =>
            m.Bids.Where(b => b.PromotionId != Player.Id)
                .OrderByDescending(b => Appeal(f, PromotionById(b.PromotionId), b.Show, b.Win)).FirstOrDefault();

        // ------------------------------------------------------------------ the weekly market

        /// <summary>A contract has just used its last fight. Bidding opens until the grace period ends.</summary>
        private void OpenEndingDeal(Fighter f, Promotion from, Contract c)
        {
            var m = new MarketEntry { FighterId = f.Id, FromId = from.Id, OpenedWeek = Week, DecideWeek = c.ExpiresWeek };
            Market.Add(m);
            if (!from.IsPlayer)
            {
                bool worthKeeping = Rankings(from, f.WeightClass).IndexOf(f) < 6 || IsChampion(f) || f.Hype >= 40;
                if (worthKeeping && _rng.Chance(from.KeepRate) && f.Age < 37) m.Bids.Add(AiOffer(from, f));
            }
            RivalBids(m, f);
            ExtraBids(m, f);
            int rank = WorldRank(f);
            bool watch = from.IsPlayer || (rank > 0 && rank <= 10) || IsChampion(f);
            if (watch && !from.IsPlayer)
                Say($"CONTRACT WATCH: {f.FullName} ({from.Short} {f.WeightClass}, {f.Record}{(WorldRank(f) > 0 ? $", world #{WorldRank(f)}" : "")}) is in the last weeks of their deal. Bids close week {m.DecideWeek % 52 + 1}.", true);
        }

        /// <summary>Promotions that need this fighter put in offers.</summary>
        private void RivalBids(MarketEntry m, Fighter f)
        {
            foreach (var q in Promotions.Where(q => !q.IsPlayer && q.Id != m.FromId && m.Bids.All(b => b.PromotionId != q.Id)))
            {
                if (!Wants(q, f) || !_rng.Chance(0.6)) continue;
                var bid = AiOffer(q, f);
                m.Bids.Add(bid);
                var from = m.FromId == "" ? null : PromotionById(m.FromId);
                if (from?.IsPlayer == true)
                    Say($"{q.Name} has offered {f.FullName} ${bid.Show:N0} to show and ${bid.Win:N0} to win. Beat it by week {m.DecideWeek % 52 + 1} or lose them.", true);
            }
        }

        private bool Wants(Promotion q, Fighter f)
        {
            if (f.Age >= 37) return false;
            var mine = Rankings(q, f.WeightClass);
            if (mine.Count >= q.RosterTarget + 2) return false;
            if (mine.Count < q.RosterTarget && f.Attributes.Overall >= 52) return true;
            // Would they be a contender here?
            if (mine.Count >= 3 && f.Elo > mine[2].Elo) return true;
            // The giant wants anyone the world rates.
            int wr = WorldRank(f);
            return q.Spend >= 1.2 && wr > 0 && wr <= 10;
        }

        private Bid AiOffer(Promotion q, Fighter f)
        {
            bool champ = IsChampion(f);
            double k = q.Spend * _rng.Range(0.95, 1.15);
            return new Bid
            {
                PromotionId = q.Id, Week = Week, Fights = _rng.Range(3, 7),
                Show = Agents.RoundMoney(Agents.AskingShow(f, champ, q.Reputation) * k), Win = Agents.RoundMoney(Agents.AskingWin(f, champ, q.Reputation) * k),
            };
        }

        /// <summary>Good free agents don't sit around: open a short bidding window for them.</summary>
        private void OpenFreeAgents()
        {
            foreach (var f in FreeAgents.Where(f => (f.Attributes.Overall >= 60 || f.Hype >= 40) && f.Age < 37 && MarketFor(f) == null && !Referrals.Any(x => x.FighterId == f.Id)).ToList())
            {
                var m = new MarketEntry { FighterId = f.Id, OpenedWeek = Week, DecideWeek = Week + FreeAgentWindowWeeks };
                RivalBids(m, f);
                if (m.Bids.Count > 0) Market.Add(m);
            }
        }

        /// <summary>Deadlines: each fighter signs with the best offer, or walks into free agency.</summary>
        private void CloseMarket()
        {
            foreach (var m in Market.Where(m => Week >= m.DecideWeek).ToList())
            {
                Market.Remove(m);
                var f = FighterById(m.FighterId)!;
                if (f.Retired) continue;
                var from = m.FromId == "" ? null : PromotionById(m.FromId);
                var current = ContractOf(f.Id);
                // Re-signed or signed elsewhere already: nothing to decide.
                if (current != null && current.FightsLeft > 0) continue;

                var best = BestRivalBid(m, f);
                if (best == null)
                {
                    if (from != null) LeaveFor(f, null);
                    continue;
                }
                var to = PromotionById(best.PromotionId);
                int wr = WorldRank(f);
                bool big = wr > 0 && wr <= 10;
                LeaveFor(f, to);
                SignContract(f, to, best.Show, best.Win, best.Fights);
                if (from == to) { if (big) Say($"{f.FullName} re-signs with {to.Name}.", false); }
                else if (from != null && from.IsPlayer) Say($"POACHED: {f.FullName} leaves you for {to.Name} (${best.Show:N0} + ${best.Win:N0}).", true);
                else if (from != null) Say($"POACHED: {to.Name} signs {f.FullName} away from {from.Name}.", Newsworthy(f) || big);
                else Say($"{to.Name} wins the bidding for free agent {f.FullName}.", big);
            }
        }

        /// <summary>A fighter leaves their promotion (for another, or for free agency). Belts they held are vacated.</summary>
        private void LeaveFor(Fighter f, Promotion? to)
        {
            var old = EmployerOf(f);
            if (old == null || old == to) return;
            old.Contracts.RemoveAll(c => c.FighterId == f.Id);
            Touch();
            foreach (var wc in old.Champions.Where(x => x.Value == f.Id).Select(x => x.Key).ToList())
            {
                old.Champions.Remove(wc);
                Say($"The {old.Name} {wc} title is vacant: {f.FullName} has left.", old.IsPlayer || Newsworthy(f));
            }
            if (to == null) Say($"{f.FullName} is now a free agent{(old.IsPlayer ? $", after leaving {old.Name}" : $" after their {old.Short} deal ran out")}.", old.IsPlayer || f.Hype >= 50);
        }

        // ------------------------------------------------------------------ the player joins a bidding war

        /// <summary>
        /// The agent checks your offer against rival bids. Beat the best one and they sign now.
        /// Returns null when there's no bidding war for this fighter.
        /// </summary>
        private Negotiation? AgainstRivals(Fighter f, int show, int win, int fights)
        {
            var m = MarketFor(f);
            if (m == null) return null;
            var best = BestRivalBid(m, f);
            if (best == null) return null;
            var rival = PromotionById(best.PromotionId);
            double theirs = Appeal(f, rival, best.Show, best.Win), ours = Appeal(f, Player, show, win);
            if (ours >= theirs * 1.02) return null; // you win the bidding; the normal agent answer applies
            double up = theirs * 1.03 / Math.Max(1, ours);
            int cs = Agents.RoundMoney(show * up + 499), cw = Agents.RoundMoney(win * up + 499);
            return new Negotiation
            {
                Answer = AgentAnswer.Counter, CounterShow = cs, CounterWin = cw,
                Message = $"{f.FullName}'s agent: \"{rival.Name} has offered ${best.Show:N0} to show and ${best.Win:N0} to win. To beat that with your name, it's ${cs:N0} and ${cw:N0}. Bids close week {m.DecideWeek % 52 + 1}.\"",
            };
        }

        // ------------------------------------------------------------------ buyouts

        /// <summary>What a rival wants to release a fighter from a running contract, or null if they won't sell.</summary>
        public int? BuyoutFee(Fighter f, out string why)
        {
            why = "";
            var c = ContractOf(f.Id);
            var p = EmployerOf(f);
            if (c == null || p == null) { why = $"{f.FullName} is a free agent. Just sign them."; return null; }
            if (p.IsPlayer) { why = $"{f.FullName} already fights for you."; return null; }
            if (c.FightsLeft <= 0) { why = $"{f.FullName}'s deal is ending anyway. Bid for them with `sign`."; return null; }
            bool champ = IsChampion(f);
            // Small shows hold on to their champion; a big promotion will sell anyone at a big enough price.
            if (champ && p.Spend < 1.0) { why = $"{p.Name} won't sell their champion at any price."; return null; }
            int rank = Rankings(p, f.WeightClass).IndexOf(f);
            double k = 0.9 + (rank >= 0 && rank < 3 ? 0.5 : rank >= 0 && rank < 5 && p.Spend >= 1.2 ? 0.8 : 0) + f.Hype / 200.0 + Agents.Star(f) * 1.5;
            // They price their star at what the star is worth to them today, not what the old deal says,
            // and a short deal left doesn't make them cheap.
            int worth = Math.Max(c.ShowPurse, Agents.AskingShow(f, champ, p.Reputation));
            return Agents.RoundMoney(Math.Min(4, Math.Max(2, c.FightsLeft)) * worth * 1.5 * k * p.Spend * (champ ? 1.6 : 1));
        }

        /// <summary>Buys a fighter out of a rival contract and signs them, if their agent agrees to your terms.</summary>
        public Negotiation Buyout(Fighter f, int show, int win, int fights)
        {
            var fee = BuyoutFee(f, out var why);
            if (fee == null) return new Negotiation { Answer = AgentAnswer.Declined, Message = why };
            if (Player.Money < fee.Value) return new Negotiation { Answer = AgentAnswer.Declined, Message = $"The buyout is ${fee.Value:N0}. You have ${Player.Money:N0}." };
            var from = EmployerOf(f)!;
            var answer = Agents.Answer(f, false, show, win, fights, Player);
            if (answer.Answer != AgentAnswer.Accepted)
            {
                answer.Message = $"{from.Name} would take ${fee.Value:N0}, but {answer.Message}";
                return answer;
            }
            Player.Money -= fee.Value;
            LeaveFor(f, Player);
            SignContract(f, Player, show, win, fights);
            Say($"BUYOUT: you pay {from.Name} ${fee.Value:N0} and sign {f.FullName} for {fights} fights at ${show:N0} + ${win:N0}.", true);
            return new Negotiation { Answer = AgentAnswer.Accepted, Message = $"Done. {from.Name} takes ${fee.Value:N0}, and {f.FullName} is yours." };
        }
    }
}
