using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// Something that needs your call: a fighter asking for a raise, an injury before a card, a sponsor's
    /// offer, a rival sniffing around one of your stars. Each has a few options and a default that
    /// happens if you let it sit past the deadline.
    /// </summary>
    public sealed class Decision
    {
        public int Id { get; set; }
        public int Week { get; set; }
        public int ExpiresWeek { get; set; }
        public string Kind { get; set; } = "";
        public string Title { get; set; } = "";
        public string Text { get; set; } = "";
        public List<string> Options { get; set; } = new List<string>();
        /// <summary>What happens if you don't answer in time.</summary>
        public int Default { get; set; }
        public List<string> FighterIds { get; set; } = new List<string>();
        public bool Resolved { get; set; }
        public int Chosen { get; set; } = -1;
        public string Outcome { get; set; } = "";
        /// <summary>A decision that really moves the promotion: money, a star, a deal. Small ones are flagged so the UI can play them down.</summary>
        public bool Big { get; set; }
        internal Func<int, string> Apply { get; set; } = _ => "";
    }

    public sealed partial class GameWorld
    {
        public List<Decision> Inbox { get; } = new List<Decision>();
        /// <summary>Decisions that always matter: money deals, the investor, losing a star or a gym, a hurt fighter on a card.</summary>
        private static readonly HashSet<string> BigKinds = new HashSet<string> { "TvDeal", "Bailout", "GymOutbid", "Injury", "MainEvent", "Raise", "ShortCard" };
        /// <summary>Quiet-week decisions come at most this often, so the inbox stays about big calls, not chores.</summary>
        public const int QuietDecisionGapWeeks = 5;
        private int _lastQuietDecision = -100;
        public IEnumerable<Decision> OpenDecisions => Inbox.Where(d => !d.Resolved);
        private int _decisionIds;

        private void Decide(Decision d)
        {
            d.Id = ++_decisionIds;
            d.Week = Week;
            d.Big = d.Big || BigKinds.Contains(d.Kind);
            if (d.ExpiresWeek <= Week) d.ExpiresWeek = Week + 2;
            Inbox.Add(d);
        }

        /// <summary>Answers a decision. Returns what happened.</summary>
        public string Answer(int id, int option)
        {
            var d = Inbox.FirstOrDefault(x => x.Id == id);
            if (d == null) return "No such decision.";
            if (d.Resolved) return "You've already decided that one.";
            if (option < 0 || option >= d.Options.Count) return "Pick one of the options.";
            d.Resolved = true;
            d.Chosen = option;
            d.Outcome = d.Apply(option);
            return d.Outcome;
        }

        /// <summary>Weekly: lapsed decisions take their default; quiet weeks get something to deal with.</summary>
        private void InboxWeek()
        {
            foreach (var d in OpenDecisions.Where(d => Week >= d.ExpiresWeek).ToList())
            {
                d.Resolved = true;
                d.Chosen = d.Default;
                d.Outcome = d.Apply(d.Default);
                Say($"You didn't answer \"{d.Title}\" in time: {d.Outcome}", true);
            }
            // Quiet weeks only bring something when nothing has landed for a while, and it's worth deciding.
            if (Roster(Player).Any() && !OpenDecisions.Any() && Week - _lastQuietDecision >= QuietDecisionGapWeeks
                && !Inbox.Any(d => Week - d.Week < 3) && _rng.Chance(0.5))
            {
                _lastQuietDecision = Week;
                QuietWeekDecision();
            }
            if (Inbox.Count > 300) Inbox.RemoveRange(0, Inbox.Count - 300);
        }

        /// <summary>Something small but real to decide when nothing else is going on.</summary>
        private void QuietWeekDecision()
        {
            var roster = Roster(Player).ToList();
            int pick = _rng.Range(0, 4);
            if (pick == 0)
            {
                // A fighter feels underpaid.
                var f = roster.Where(x => ContractOf(x.Id)!.FightsLeft > 0 && ContractOf(x.Id)!.ShowPurse < Agents.AskingShow(x, IsChampion(x)) * 0.8
                                          && x.Fights.Count > 0 && x.Fights[^1].Result == "W" && (x.Hype >= 25 || x.Attributes.Overall >= 60))
                    .OrderByDescending(x => x.Hype).FirstOrDefault();
                if (f != null) { Decide(RaiseDecision(f)); return; }
            }
            if (pick <= 1)
            {
                // Media only matters when there's a fight to sell: the headliner of your next card.
                var next = Upcoming.OrderBy(e => e.Week).FirstOrDefault(e => e.Bouts.Count > 0 && e.Week - Week <= 4);
                if (next != null)
                {
                    var main = next.Bouts[0];
                    Decide(MediaDecision(FighterById(main.AId)!, FighterById(main.BId)!, next));
                    return;
                }
                pick = 2;
            }
            if (pick == 2)
            {
                var f = roster.Where(x => x.Fights.Count > 0 && x.Fights[^1].Result == "L").OrderBy(_ => _rng.NextDouble()).FirstOrDefault()
                        ?? roster.OrderBy(_ => _rng.NextDouble()).First();
                Decide(CampDecision(f));
                return;
            }
            // A local promoter wants to co-promote: quick money, a little less prestige.
            int cash = Agents.RoundMoney(15_000 + Player.Reputation * 500);
            Decide(new Decision
            {
                Kind = "CoPromotion", Title = "A local promoter wants your fighters",
                Text = $"A regional show will pay ${cash:N0} to put two of your prospects on their card. Easy money, but it says you're small-time.",
                Options = { $"Take the ${cash:N0}", "No thanks" }, Default = 1,
                Apply = o =>
                {
                    if (o == 1) return "You passed.";
                    Player.Money += cash;
                    Player.Reputation = Math.Max(0, Player.Reputation - 1);
                    return $"You take ${cash:N0}. Reputation slips a point.";
                },
            });
        }

        private Decision RaiseDecision(Fighter f)
        {
            var c = ContractOf(f.Id)!;
            int ask = Agents.RoundMoney(Math.Max(c.ShowPurse * 1.2, Agents.AskingShow(f, IsChampion(f)) * 0.9));
            return new Decision
            {
                Kind = "Raise", Title = $"{f.FullName} wants a raise", FighterIds = { f.Id },
                Text = $"{f.LastName} makes ${c.ShowPurse:N0} to show and thinks they're worth ${ask:N0}. Their agent is making noise.",
                Options = { $"Give them ${ask:N0}", "Meet halfway", "Tell them to earn it" }, Default = 2,
                Apply = o =>
                {
                    var con = ContractOf(f.Id);
                    if (con == null) return $"{f.LastName} is gone anyway.";
                    if (o == 0) { con.ShowPurse = ask; f.Hype = Math.Min(100, f.Hype + 2); Remember(f, MemoryKind.Respect, "the raise when they asked", 12); return $"{f.LastName} is happy. New purse ${ask:N0}."; }
                    if (o == 1)
                    {
                        con.ShowPurse = Agents.RoundMoney((con.ShowPurse + ask) / 2.0);
                        ChangeMood(f, f.Has(Trait.Mercenary) ? -3 : 2);
                        return $"{f.LastName} takes ${con.ShowPurse:N0}, grudgingly.";
                    }
                    // Unhappy fighters are easy pickings for rivals when the deal ends.
                    _unhappy.Add(f.Id);
                    Remember(f, MemoryKind.Refused, "being told to earn a raise", f.Has(Trait.Mercenary) || f.Has(Trait.Hothead) ? -18 : f.Has(Trait.Grinder) ? -6 : -12);
                    return $"{f.LastName} isn't happy. Expect them to listen to other offers when the deal ends.";
                },
            };
        }

        private Decision MediaDecision(Fighter f, Fighter rival, FightNight e)
        {
            return new Decision
            {
                Kind = "FightWeek", Title = $"How do you sell {e.Name}?", FighterIds = { f.Id, rival.Id }, ExpiresWeek = Math.Min(e.Week, Week + 2),
                Text = $"The big podcasts want {f.LastName} and {rival.LastName} before {e.Name}. A heated build sells tickets and PPV, but it can blow up in your face. A quiet build is safe.",
                Options = { "Let them go at each other", "Sell the sport, keep it respectful", "No media" }, Default = 2,
                Apply = o =>
                {
                    if (o == 2) return "No media tour. The fight sells on its own.";
                    if (o == 1)
                    {
                        f.Hype = Math.Min(100, f.Hype + 2); rival.Hype = Math.Min(100, rival.Hype + 2);
                        return $"Both come across well. Hype +2 each; the main event draws a little more.";
                    }
                    var rng = StoryRng("media" + f.Id + e.Id);
                    f.Hype = Math.Min(100, f.Hype + 5); rival.Hype = Math.Min(100, rival.Hype + 5);
                    AddHeat(f, rival, 25);
                    if (rng.Chance(0.25))
                    {
                        Player.Reputation = Math.Max(0, Player.Reputation - 2);
                        return $"It gets ugly and it's everywhere. Hype +5 each and real bad blood (+25 heat), but your reputation drops 2.";
                    }
                    return $"They light it up. Hype +5 each and real bad blood (+25 heat): the main event will sell more.";
                },
            };
        }

        private Decision CampDecision(Fighter f)
        {
            int cost = Agents.RoundMoney(5_000 + f.Attributes.Overall * 100);
            return new Decision
            {
                Kind = "Camp", Title = $"{f.FullName} wants a proper training camp", FighterIds = { f.Id },
                Text = $"{f.LastName} wants to spend a month at an elite camp abroad: ${cost:N0}, paid by you. Five ratings would go up 2 each, and it keeps them happy at contract time.",
                Options = { $"Pay the ${cost:N0}", "Not this time" }, Default = 1,
                Apply = o =>
                {
                    if (o == 1) return "They stay home.";
                    Player.Money -= cost;
                    var raised = Attributes.All.Where(id => f.Ceiling[id] > f.Attributes[id]).OrderBy(_ => _rng.NextDouble()).Take(5).ToList();
                    foreach (var id in raised) f.Attributes[id] = Math.Min(f.Ceiling[id], f.Attributes[id] + 2);
                    _unhappy.Remove(f.Id);
                    Remember(f, MemoryKind.Respect, "paying for a camp abroad", 8);
                    return $"{f.LastName} comes back sharper: {raised.Count} ratings up 2 each, and they're happy with you.";
                },
            };
        }

        private Decision InjuryDecision(FightNight e, Bout b, Fighter f, bool serious, int weeks)
        {
            int weeksToEvent = e.Week - Week;
            bool canRisk = !serious && weeks - weeksToEvent <= 2;
            var d = new Decision
            {
                Kind = "Injury", Title = $"{f.FullName} is hurt before {e.Name}", FighterIds = { f.Id }, ExpiresWeek = Math.Min(e.Week, Week + 2),
                Text = serious ? $"{f.LastName} has a serious injury and can't fight on {e.Name}. Pull the bout, or find a replacement from your roster."
                    : $"{f.LastName} tweaked something in training. The doctors say {weeks} weeks; the event is in {weeksToEvent}.",
                Options = canRisk ? new List<string> { "Pull them from the card", "Let them fight hurt" } : new List<string> { "Pull them from the card" },
                Default = 0,
            };
            d.Apply = o =>
            {
                if (!e.Bouts.Contains(b)) return "That bout is already off.";
                if (o == 1)
                {
                    // Fighting hurt: they're cleared, but it might go wrong in fight week.
                    f.UnavailableUntilWeek = Week;
                    if (StoryRng("hurt" + f.Id).Chance(0.35)) _hurtFighters.Add(f.Id);
                    return $"{f.LastName} will fight hurt. Fingers crossed.";
                }
                e.Bouts.Remove(b);
                Reorder(e);
                return $"{f.LastName} is off the card. The bout is cancelled.";
            };
            return d;
        }

        /// <summary>Fighters you refused, who'll listen to rival offers when their deal ends.</summary>
        private readonly HashSet<string> _unhappy = new HashSet<string>();
        /// <summary>Fighters fighting through an injury that may not hold up.</summary>
        private readonly HashSet<string> _hurtFighters = new HashSet<string>();
    }
}
