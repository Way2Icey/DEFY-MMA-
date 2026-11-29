using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Game
{
    public enum BoutStance { Accept, Demand, Decline }

    /// <summary>A fighter's answer when you offer them a bout.</summary>
    public sealed class BoutAnswer
    {
        public Fighter Fighter { get; set; } = null!;
        public BoutStance Stance { get; set; }
        /// <summary>Extra show money they want for this bout only.</summary>
        public int ExtraPurse { get; set; }
        /// <summary>What they say, in their own words.</summary>
        public string Line { get; set; } = "";
        /// <summary>True if this is a fight they've been asking for.</summary>
        public bool Wanted { get; set; }
    }

    public sealed class BoutProposal
    {
        public FightNight Event { get; set; } = null!;
        public Fighter A { get; set; } = null!;
        public Fighter B { get; set; } = null!;
        public bool Title { get; set; }
        public CardSegment Segment { get; set; }
        public BoutAnswer AnswerA { get; set; } = null!;
        public BoutAnswer AnswerB { get; set; } = null!;
        public FanInterest Fans { get; set; } = null!;
        public bool Declined => AnswerA.Stance == BoutStance.Decline || AnswerB.Stance == BoutStance.Decline;
        public int ExtraTotal => AnswerA.ExtraPurse + AnswerB.ExtraPurse;
    }

    /// <summary>How badly fans want a fight, 0 to 100, and why.</summary>
    public sealed class FanInterest
    {
        public int Score { get; set; }
        public List<string> Reasons { get; set; } = new List<string>();

        public string Bars(int width = 10)
        {
            int n = (int)Math.Round(Score / 100.0 * width);
            return new string('#', n) + new string('.', width - n);
        }

        public string Label => Score >= 80 ? "Must-see" : Score >= 60 ? "Big fight" : Score >= 40 ? "Fans are interested" : Score >= 20 ? "Filler" : "Nobody asked for this";
    }

    /// <summary>
    /// Fan demand, and talking fighters into fights. Fighters have their own ideas: some won't take
    /// the dangerous contender yet, some want more money for a short-notice main event, and some
    /// have been begging for one particular fight.
    /// </summary>
    public sealed partial class GameWorld
    {
        private readonly Dictionary<string, (int rounds, int coolUntil, int strikes)> _agentTalks = new Dictionary<string, (int, int, int)>();
        private readonly Dictionary<string, int> _declined = new Dictionary<string, int>();
        private static string PairKey(Fighter a, Fighter b) => string.CompareOrdinal(a.Id, b.Id) < 0 ? a.Id + "|" + b.Id : b.Id + "|" + a.Id;

        /// <summary>True when one of them turned this fight down in the last six weeks.</summary>
        public bool RecentlyDeclined(Fighter a, Fighter b) => _declined.TryGetValue(PairKey(a, b), out var w) && Week - w < 6;

        // ------------------------------------------------------------------ what the fans want

        public FanInterest Fans(Fighter a, Fighter b, bool title)
        {
            var fi = new FanInterest();
            double s = (a.Hype + b.Hype) / 2.0 * 0.55 + Math.Min(a.Hype, b.Hype) * 0.15;

            var p = EmployerOf(a);
            var ranks = p == null ? new List<Fighter>() : Rankings(p, a.WeightClass);
            int ra = ranks.IndexOf(a), rb = ranks.IndexOf(b);
            if (title) { s += 20; fi.Reasons.Add("Title fight"); }
            else if (ranks.Count >= 6 && ra >= 0 && rb >= 0 && ra < 5 && rb < 5) { s += 10; fi.Reasons.Add("Top-5 clash"); }

            double closeness = Math.Max(0, 1 - Math.Abs(a.Elo - b.Elo) / 200);
            s += 15 * closeness;
            if (closeness > 0.8) fi.Reasons.Add("Evenly matched");
            else if (closeness < 0.2) fi.Reasons.Add("Mismatch");

            int styleA = a.Attributes.StrikingOverall - a.Attributes.GrapplingOverall;
            int styleB = b.Attributes.StrikingOverall - b.Attributes.GrapplingOverall;
            if ((styleA >= 10 && styleB <= -10) || (styleA <= -10 && styleB >= 10)) { s += 8; fi.Reasons.Add("Striker vs grappler"); }
            if (a.Attributes.Power >= 75 && b.Attributes.Power >= 75) { s += 6; fi.Reasons.Add("Two big punchers"); }

            foreach (var f in new[] { a, b })
                if (f.Record.Losses == 0 && f.Record.Wins >= 5) { s += 6; fi.Reasons.Add($"{f.LastName} is unbeaten"); }

            double heat = HeatBetween(a, b);
            if (heat > 0) { s += heat * 0.4; fi.Reasons.Add(heat >= 25 ? "Bad blood: rematch" : "History between them"); }

            s += StoryInterest(a, b, fi.Reasons);
            foreach (var f in new[] { a, b })
            {
                int wr = WorldRank(f);
                if (wr > 0 && wr <= 5) { s += 6 - wr; fi.Reasons.Add($"{f.LastName} is world #{wr}"); }
            }

            if (a.Hometown == b.Hometown) { s += 8; fi.Reasons.Add("Hometown rivals"); }
            else if (a.Country != b.Country && a.Hype >= 40 && b.Hype >= 40) { s += 3; fi.Reasons.Add($"{a.Country} vs {b.Country}"); }

            fi.Score = (int)Math.Max(0, Math.Min(100, Math.Round(s)));
            return fi;
        }

        /// <summary>The fights fans most want from your roster right now.</summary>
        public List<(Fighter a, Fighter b, FanInterest fans)> FanWishlist(Promotion p, WeightClass? only = null, int count = 10)
        {
            var list = new List<(Fighter, Fighter, FanInterest)>();
            foreach (var g in Roster(p).Where(f => only == null || f.WeightClass == only).GroupBy(f => f.WeightClass))
            {
                var fs = g.ToList();
                p.Champions.TryGetValue(g.Key, out var champ);
                for (int i = 0; i < fs.Count; i++)
                    for (int j = i + 1; j < fs.Count; j++)
                        if (!RecentlyDeclined(fs[i], fs[j])) list.Add((fs[i], fs[j], Fans(fs[i], fs[j], champ == fs[i].Id || champ == fs[j].Id)));
            }
            return list.OrderByDescending(x => x.Item3.Score).Take(count).ToList();
        }

        // ------------------------------------------------------------------ what the fighters want

        /// <summary>Fights this fighter is asking for, in plain words.</summary>
        public List<string> Wants(Fighter f)
        {
            var wants = new List<string>();
            var p = EmployerOf(f);
            if (p == null) return wants;
            var ranks = Rankings(p, f.WeightClass);
            int rank = ranks.IndexOf(f);
            bool champ = IsChampion(f);
            // A title shot is earned: a real contender in a division with a belt, coming off wins.
            var recent = f.Fights.Skip(Math.Max(0, f.Fights.Count - 3)).ToList();
            bool rolling = recent.Count == 0 ? f.Record.Wins > f.Record.Losses : recent.Count(x => x.Result == "W") * 2 > recent.Count;
            if (!champ && p.Belts.Contains(f.WeightClass) && ranks.Count >= 4 && rank >= 0 && rank <= 1 && rolling) wants.Add("a title shot");
            foreach (var o in Pros.Where(o => o != f && HeatBetween(f, o) >= 20 && EmployerOf(o) == p).OrderByDescending(o => HeatBetween(f, o)).Take(2))
                wants.Add($"the rematch with {o.FullName}");
            if (Callouts.TryGetValue(f.Id, out var called) && FighterById(called) is Fighter target)
                wants.Insert(0, $"{target.FullName}: they called them out");
            if (ActiveArc(f, ArcKind.Comeback) != null) wants.Add("a winnable fight to get back on track");
            if (ActiveArc(f, ArcKind.Redemption) != null) wants.Add("a rematch for the belt");
            var star = ranks.Where(o => o != f && o.Hype >= f.Hype + 20).OrderByDescending(o => o.Hype).FirstOrDefault();
            if (star != null && !champ) wants.Add($"a big-money fight with {star.FullName}");
            var c = ContractOf(f.Id);
            if (c != null && c.ShowPurse < Agents.AskingShow(f, champ) * 0.65) wants.Add("a raise: they think they're underpaid");
            if (f.LastFightWeek >= 0 && Week - f.LastFightWeek > 20) wants.Add("to get back in there: it's been a while");
            foreach (var pr in Promises.Where(x => x.FighterId == f.Id))
                wants.Add($"the promise kept: {pr.Text}, by week {pr.DeadlineWeek % 52 + 1} of year {pr.DeadlineWeek / 52 + 1}");
            if (f.Has(Trait.Loyal) && f.RegionId != (p.HomeRegionId) && !Promises.Any(x => x.FighterId == f.Id && x.Kind == "HomeFight"))
                wants.Add($"to fight at home in {f.Country} one day");
            return wants;
        }

        /// <summary>Asks one fighter about a bout. Answers are stable for the same bout in the same week.</summary>
        public BoutAnswer AskFighter(Fighter me, Fighter opp, FightNight e, bool title, bool mainEvent, CardSegment segment = CardSegment.MainCard)
        {
            var rng = new Rng(Hash(me.Id, opp.Id, Week));
            var p = PromotionById(e.PromotionId);
            var ranks = Rankings(p, me.WeightClass);
            int myRank = ranks.IndexOf(me), oppRank = ranks.IndexOf(opp);
            bool champ = p.Champions.TryGetValue(me.WeightClass, out var cid) && cid == me.Id;
            bool oppChamp = p.Champions.TryGetValue(me.WeightClass, out var cid2) && cid2 == opp.Id;
            var contract = ContractOf(me.Id)!;
            string O = opp.LastName;

            bool mine = p.IsPlayer;
            string mood = me.Persona.MoodLabel;

            // Friends don't want to fight each other. Mercenaries will, for a price.
            if (AreFriends(me, opp))
            {
                if (me.Has(Trait.Mercenary))
                {
                    int extra = Agents.RoundMoney(Math.Max(1000, contract.ShowPurse * 0.5));
                    return new BoutAnswer { Fighter = me, Stance = BoutStance.Demand, ExtraPurse = extra, Line = $"\"{O}'s my friend. Business is business, though: ${extra:N0} extra and I'll do it.\"" };
                }
                string bondWhy = BondReason(me, opp);
                return new BoutAnswer { Fighter = me, Stance = BoutStance.Decline, Line = $"\"{O}? No. {(bondWhy.StartsWith("Came up together") ? "We came up together" : "That's my friend")}. Find me someone else.\"" };
            }

            // Fights they've been asking for: they're in, and they say so.
            bool calledOut = Callouts.TryGetValue(me.Id, out var co) && co == opp.Id;
            bool wasCalled = Callouts.TryGetValue(opp.Id, out var co2) && co2 == me.Id && !me.Has(Trait.FrontRunner);
            if (calledOut || wasCalled)
                return new BoutAnswer
                {
                    Fighter = me, Stance = BoutStance.Accept, Wanted = true,
                    Line = calledOut ? $"\"I called {O} out for a reason. Book it.\"" : $"\"{O} wants me? {O} gets me.\"",
                };
            bool rematch = HeatBetween(me, opp) >= 20 || BondBetween(me, opp) <= -FriendBond;
            bool titleShot = title && !champ;
            bool payday = opp.Hype >= me.Hype + 20;
            if (rematch || titleShot || payday)
            {
                string line = rematch ? (me.Fights.Any(x => x.OpponentId == opp.Id) ? $"\"Finally. I've been waiting for {O} again since that night.\"" : $"\"I can't stand {O}. Book it before I change my mind.\"")
                    : titleShot ? $"\"The belt? Where do I sign? Tell {O} I'm coming for it.\""
                    : $"\"{O}'s the biggest name out there. That's the fight that changes my life.\"";
                return new BoutAnswer { Fighter = me, Stance = BoutStance.Accept, Line = line, Wanted = true };
            }

            // Stars don't fight on the prelims without a reason.
            if (segment != CardSegment.MainCard && (me.Hype >= 50 || champ) && !title)
            {
                if (me.Has(Trait.Grinder))
                    return new BoutAnswer { Fighter = me, Stance = BoutStance.Accept, Line = "\"Prelims, main card, parking lot. I'll fight anywhere.\"" };
                bool proud = me.Has(Trait.Showman) || champ || segment == CardSegment.EarlyPrelims;
                if (proud && rng.Chance(0.6))
                    return new BoutAnswer { Fighter = me, Stance = BoutStance.Decline, Line = $"\"The {(segment == CardSegment.Prelims ? "prelims" : "early prelims")}? Do you know who I am? Put me on the main card.\"" };
                int extra = Agents.RoundMoney(Math.Max(1000, contract.ShowPurse * 0.3));
                return new BoutAnswer { Fighter = me, Stance = BoutStance.Demand, ExtraPurse = extra, Line = $"\"I'm a main card fighter. If you want me on the prelims, it's ${extra:N0} extra.\"" };
            }

            // Ducking: how dangerous is this for them, and are they the type to avoid it?
            double danger = (opp.Elo - me.Elo) / 100.0 + (oppRank == 0 || oppChamp ? 0.5 : 0);
            if (champ) danger += 0.3; // champions protect the belt
            double duck = 0.15 + (me.Has(Trait.FrontRunner) ? 0.3 : 0) + (me.Has(Trait.Mercenary) ? 0.1 : 0)
                          - (me.Has(Trait.Clutch) ? 0.3 : 0) - (me.Has(Trait.Showman) ? 0.15 : 0) - (me.Attributes.Heart - 50) / 200.0
                          - (me.Has(Trait.Hothead) ? 0.2 : 0) - (me.Has(Trait.Grinder) ? 0.15 : 0) + (mine && mood == "Bitter" ? 0.1 : 0);
            double pDecline = Math.Max(0, Math.Min(0.8, duck * danger));
            if (danger > 0.4 && rng.Chance(pDecline))
            {
                string line = champ ? $"\"Why would I give {O} a shot? Let them earn it. Get me someone else.\""
                    : oppRank == 0 ? $"\"Not {O}. Not yet. Give me one more fight to get ready.\""
                    : $"\"{O}? I'll pass. That's a lot of risk for not much reward.\"";
                return new BoutAnswer { Fighter = me, Stance = BoutStance.Decline, Line = line };
            }

            // Money: what makes this bout worth more to them.
            double bump = 0;
            var why = new List<string>();
            if (mainEvent) { bump += 0.15; why.Add("headlining"); }
            if (title) { bump += 0.25; why.Add("a title fight"); }
            if (e.Week - Week < 4) { bump += 0.2; why.Add("short notice"); }
            if (danger > 0.5) { bump += 0.2; why.Add($"a dangerous fight with {O}"); }
            if (contract.ShowPurse < Agents.AskingShow(me, champ) * 0.65) { bump += 0.2; why.Add("being underpaid"); }
            if (mine && mood == "Bitter") { bump += 0.15; why.Add("the way you've treated me"); }
            double pDemand = 0.15 + bump + (me.Has(Trait.Mercenary) ? 0.5 : 0) - (GenerousBonuses(e) ? 0.15 : 0)
                             - (me.Has(Trait.Grinder) ? 0.15 : 0) + (mine && mood == "Bitter" ? 0.25 : mine && mood == "Happy" ? -0.1 : 0);
            if (bump > 0 && rng.Chance(Math.Min(0.95, pDemand)))
            {
                int extra = Agents.RoundMoney(contract.ShowPurse * bump * (me.Has(Trait.Mercenary) ? 1.5 : 1));
                return new BoutAnswer
                {
                    Fighter = me, Stance = BoutStance.Demand, ExtraPurse = Math.Max(500, extra),
                    Line = $"\"For {string.Join(" and ", why)}? I want ${Math.Max(500, extra):N0} on top of my purse.\"",
                };
            }

            string accept = me.Has(Trait.Grinder) ? rng.Pick(new[] { "\"Okay.\"", "\"Tell me when and where.\"", "\"Back to work, then.\"" })
                : me.Has(Trait.Hothead) ? rng.Pick(new[] { $"\"{O}? I'll put them through the fence.\"", $"\"Get {O} in there. I'm ready now.\"" })
                : me.Has(Trait.Showman) ? rng.Pick(new[] { $"\"{O}'s getting the biggest payday of their life. Book it.\"", $"\"Me and {O}? That sells itself.\"" })
                : mine && mood == "Bitter" ? "\"Fine. Whatever. Send it over.\""
                : rng.Pick(new[] { $"\"{O}? Sure. Let's go.\"", "\"Send me the contract.\"", $"\"I'll be ready for {O}.\"", "\"Book it.\"" });
            return new BoutAnswer { Fighter = me, Stance = BoutStance.Accept, Line = accept };
        }

        /// <summary>Offers a bout to both fighters. Nothing is booked until you confirm.</summary>
        public BoutProposal ProposeBout(FightNight e, Fighter a, Fighter b, bool title, out string? error, CardSegment? segment = null)
        {
            error = CheckBout(e, a, b, title);
            var seg = title ? CardSegment.MainCard : segment ?? (e.Bouts.Count(x => x.Segment == CardSegment.MainCard) < MaxMainCard ? CardSegment.MainCard : CardSegment.Prelims);
            if (error == null && seg == CardSegment.MainCard && e.Bouts.Count(x => x.Segment == CardSegment.MainCard) >= MaxMainCard)
                error = $"The main card is full ({MaxMainCard} bouts). Put this one on the prelims.";
            bool main = seg == CardSegment.MainCard && !e.Bouts.Any(x => x.Segment == CardSegment.MainCard);
            var pr = new BoutProposal
            {
                Event = e, A = a, B = b, Title = title,
                Segment = seg,
                AnswerA = error == null ? AskFighter(a, b, e, title, main, seg) : new BoutAnswer { Fighter = a },
                AnswerB = error == null ? AskFighter(b, a, e, title, main, seg) : new BoutAnswer { Fighter = b },
                Fans = Fans(a, b, title),
            };
            if (error == null && pr.Declined) _declined[PairKey(a, b)] = Week;
            return pr;
        }

        /// <summary>
        /// Books a proposed bout, paying what you choose on top of each purse. Paying at least most of
        /// a demand usually closes it; mercenaries want every dollar. Returns an error, or null.
        /// </summary>
        public string? ConfirmBout(BoutProposal pr, int payA, int payB)
        {
            if (pr.Declined)
                return $"{(pr.AnswerA.Stance == BoutStance.Decline ? pr.A : pr.B).FullName} turned the fight down.";
            foreach (var (ans, pay) in new[] { (pr.AnswerA, payA), (pr.AnswerB, payB) })
            {
                if (ans.Stance != BoutStance.Demand) continue;
                double need = ans.Fighter.Has(Trait.Mercenary) ? 1.0 : 0.8;
                if (pay < ans.ExtraPurse * need)
                    return $"{ans.Fighter.FullName}: \"${pay:N0}? I said ${ans.ExtraPurse:N0}. No deal.\"";
            }
            var err = AddBout(pr.Event, pr.A, pr.B, pr.Title, pr.Segment);
            if (err != null) return err;
            var bout = pr.Event.Bouts.First(x => x.AId == pr.A.Id && x.BId == pr.B.Id);
            bout.ExtraA = pr.AnswerA.Stance == BoutStance.Demand ? payA : 0;
            bout.ExtraB = pr.AnswerB.Stance == BoutStance.Demand ? payB : 0;
            return null;
        }

        /// <summary>
        /// Books a proposed bout straight away at contract terms. A fighter who wanted more money doesn't
        /// block the booking: their camp calls later, threatening to pull out unless they're paid.
        /// Returns an error, or null.
        /// </summary>
        public string? BookWithHoldouts(BoutProposal pr)
        {
            if (pr.Declined)
                return $"{(pr.AnswerA.Stance == BoutStance.Decline ? pr.A : pr.B).FullName} turned the fight down.";
            var err = AddBout(pr.Event, pr.A, pr.B, pr.Title, pr.Segment);
            if (err != null) return err;
            foreach (var ans in new[] { pr.AnswerA, pr.AnswerB })
            {
                if (ans.Stance != BoutStance.Demand || ans.ExtraPurse <= 0) continue;
                // Only a fighter with leverage holds out: a name, a belt, a mercenary, or one who's fed up with you.
                var f = ans.Fighter;
                bool leverage = f.Has(Trait.Mercenary) || f.Hype >= 35 || IsChampion(f) || f.Persona.MoodLabel == "Bitter";
                if (!leverage) continue;
                // One holdout per card is plenty of drama.
                if (pr.Event.Bouts.Any(b => b.HoldoutAsked)) continue;
                var bout = pr.Event.Bouts.FirstOrDefault(b => (b.AId == pr.A.Id && b.BId == pr.B.Id));
                if (bout != null) bout.HoldoutAsked = true;
                Decide(HoldoutDecision(pr.Event, f, f == pr.A ? pr.B : pr.A, ans.ExtraPurse));
            }
            return null;
        }

        private Decision HoldoutDecision(FightNight e, Fighter f, Fighter opp, int extra)
        {
            int half = Agents.RoundMoney(extra / 2.0);
            // A deterministic read on how serious they are, so answering never moves the world's dice.
            uint h = 2166136261;
            foreach (char ch in f.Id + opp.Id + e.Id) h = (h ^ ch) * 16777619;
            double roll = (h % 1000) / 1000.0;
            double walkIfRefused = f.Has(Trait.Mercenary) ? 0.85 : f.Has(Trait.Hothead) ? 0.6 : f.Has(Trait.Loyal) ? 0.15 : 0.4;
            double walkIfHalf = f.Has(Trait.Mercenary) ? 0.7 : f.Has(Trait.Hothead) ? 0.45 : f.Has(Trait.Loyal) ? 0.1 : 0.3;
            Bout? Find() => e.Done ? null : e.Bouts.FirstOrDefault(x => (x.AId == f.Id && x.BId == opp.Id) || (x.AId == opp.Id && x.BId == f.Id));
            string PullOut(Bout b)
            {
                e.Bouts.Remove(b);
                Reorder(e);
                ChangeMood(f, -4);
                return $"{f.LastName} pulled out. The {f.LastName} vs {opp.LastName} fight is off the card.";
            }
            void Pay(Bout b, int amount) { if (b.AId == f.Id) b.ExtraA = amount; else b.ExtraB = amount; }
            return new Decision
            {
                Kind = "Holdout", Title = $"{f.FullName} wants more for {opp.LastName}", FighterIds = { f.Id, opp.Id },
                Text = $"{f.LastName}'s camp says the {opp.LastName} fight is worth ${extra:N0} on top of the purse. Pay it, or they might pull out before {e.Name}.",
                Options = { $"Pay the ${extra:N0}", $"Offer ${half:N0}", "Hold firm: the contract stands" }, Default = 2,
                ExpiresWeek = Math.Max(Week + 1, Math.Min(Week + 2, e.Week - 1)),
                Apply = o =>
                {
                    var b = Find();
                    if (b == null) return "That fight is no longer on the card.";
                    if (o == 0) { Pay(b, extra); ChangeMood(f, 2); return $"{f.LastName} is in. ${extra:N0} extra for the night."; }
                    if (o == 1)
                    {
                        if (roll < walkIfHalf) return PullOut(b);
                        Pay(b, half); return $"{f.LastName} takes ${half:N0} and stays on the card.";
                    }
                    if (roll < walkIfRefused) return PullOut(b);
                    ChangeMood(f, -2);
                    return $"{f.LastName} grumbles but honours the contract.";
                },
            };
        }

        // ------------------------------------------------------------------ agent negotiations

        /// <summary>
        /// Contract talks with an agent, over several rounds. Each counter moves toward your number a
        /// little; lowball them twice, or drag it past five rounds, and they stop taking your calls for a few weeks.
        /// </summary>
        public Negotiation NegotiateContract(Fighter f, int show, int win, int fights)
        {
            _agentTalks.TryGetValue(f.Id, out var talk);
            if (talk.coolUntil > Week)
                return new Negotiation { Answer = AgentAnswer.Declined, Message = $"{f.FullName}'s agent isn't taking your calls until week {talk.coolUntil % 52 + 1}." };

            var preferred = PreferredLength(f);
            var answer = OfferContractCore(f, show, win, fights, talk.rounds);
            if (answer.Answer == AgentAnswer.Accepted)
            {
                _agentTalks.Remove(f.Id);
                return answer;
            }
            talk.rounds++;
            if (answer.Answer == AgentAnswer.Declined) talk.strikes++;
            if (talk.strikes >= (f.Has(Trait.Hothead) ? 1 : 2) || talk.rounds >= (f.Has(Trait.Hothead) ? 3 : 5))
            {
                talk = (0, Week + 4, 0);
                answer.Answer = AgentAnswer.Declined;
                answer.Message += f.Has(Trait.Hothead) ? $" {f.LastName} heard about the offer and told me to hang up. Call back in a month." : " We're done talking for now. Call back in a month.";
            }
            else if (fights != preferred)
                answer.Message += fights > preferred
                    ? $" And we'd rather do {preferred} fights; they want to test free agency sooner."
                    : $" And they'd like the security of {preferred} fights.";
            _agentTalks[f.Id] = talk;
            return answer;
        }

        /// <summary>
        /// What this fighter's agent would sign for with you right now, for a deal of this length: their list
        /// price with your promotion's name, their mood and the deal length priced in. Offer this and they sign.
        /// </summary>
        public int AskFor(Fighter f, int fights)
        {
            double give = ReferralDiscount(f);
            double lengthPenalty = Math.Abs(fights - PreferredLength(f)) * 0.03;
            if (f.Has(Trait.Grinder)) lengthPenalty *= 0.5;
            double mood = MoodPremium(f);
            if (f.Has(Trait.Showman) && f.Hype >= 50) mood += 0.05;
            return Agents.Quote(f, IsChampion(f), fights, Player, give - lengthPenalty - mood);
        }

        /// <summary>Young fighters on the rise want short deals; veterans want security.</summary>
        public static int PreferredLength(Fighter f) => f.Age <= 25 && f.Hype >= 30 ? 2 : f.Age >= 32 ? 6 : 4;

        private Negotiation OfferContractCore(Fighter f, int show, int win, int fights, int round)
        {
            if (!Pros.Contains(f)) return new Negotiation { Answer = AgentAnswer.Declined, Message = $"{f.FullName} isn't a pro yet." };
            var current = ContractOf(f.Id);
            if (current != null && current.PromotionId != Player.Id && current.FightsLeft > 0)
                return new Negotiation { Answer = AgentAnswer.Declined, Message = $"{f.FullName} is under contract with {PromotionById(current.PromotionId).Name}." };
            if (fights < 1 || fights > 8) return new Negotiation { Answer = AgentAnswer.Declined, Message = "Contracts run 1 to 8 fights." };

            // Agents meet you partway the longer you talk; the wrong length costs a little.
            double give = Math.Max(0, round) * 0.05 + ReferralDiscount(f);
            double lengthPenalty = round < 0 ? 0 : Math.Abs(fights - PreferredLength(f)) * 0.03;
            var rivals = AgainstRivals(f, show, win, fights);
            if (rivals != null) return rivals;
            // How you've treated them is in the price: grudges cost, kept promises and good years give back.
            double mood = MoodPremium(f);
            if (f.Has(Trait.Grinder)) lengthPenalty *= 0.5;
            if (f.Has(Trait.Showman) && f.Hype >= 50) mood += 0.05;
            var answer = Agents.Answer(f, IsChampion(f), show, win, fights, Player, give - lengthPenalty - mood);
            if (answer.Answer != AgentAnswer.Accepted) answer.Message += MoodTalk(f, mood);
            if (answer.Answer == AgentAnswer.Accepted)
            {
                var from = EmployerOf(f);
                bool poached = from != null && !from.IsPlayer;
                if (poached) LeaveFor(f, Player);
                Market.RemoveAll(m => m.FighterId == f.Id);
                Referrals.RemoveAll(x => x.FighterId == f.Id);
                SignContract(f, Player, show, win, fights);
                if (poached) Say($"POACHED: you sign {f.FullName} away from {from!.Name}.", true);
                Say($"SIGNED: {f.FullName} ({f.Record}, {f.WeightClass}) for {fights} fights at ${show:N0} + ${win:N0}.", true);
            }
            else if (answer.Answer == AgentAnswer.Counter) WordGetsOut(f);
            return answer;
        }

        private static ulong Hash(string a, string b, int week)
        {
            ulong h = 1469598103934665603UL;
            foreach (char ch in a + "|" + b + "|" + week) { h ^= ch; h *= 1099511628211UL; }
            return h;
        }
    }
}
