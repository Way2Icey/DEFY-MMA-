# DEFY MMA

A text-based MMA management sim. Scout kids at training camps, recruit them into your promotion,
build their story arcs and rivalries, and book the fights everyone wants to see. Fights play out
as a live play-by-play feed.

This repo is the engine-free prototype. Done so far: **the fight engine and live feed** (milestone 1), **fighter generation and career growth** (milestone 2), and **camps, scouts and recruiting** (milestone 3).

## Run it

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download).

```bash
# Watch a fight live (tale of the tape, play-by-play, scorecards)
dotnet run --project src/DefyMma.Cli -- fight okafor silva

# Faster: only the big moments, or just the result
dotnet run --project src/DefyMma.Cli -- fight mori petrov --speed fast
dotnet run --project src/DefyMma.Cli -- fight mori petrov --speed instant

# Replay an exact fight, or go five rounds
dotnet run --project src/DefyMma.Cli -- fight okafor silva --seed 21 --rounds 5

# Simulate thousands of fights to check balance
dotnet run --project src/DefyMma.Cli -- batch okafor silva --count 5000

# List the hand-made sample fighters
dotnet run --project src/DefyMma.Cli -- list

# Generate a world of fighters (hidden potential and traits shown for testing)
dotnet run --project src/DefyMma.Cli -- pool --count 2000 --seed 3

# Fast-forward a gem and an ordinary kid from age 15 to retirement
dotnet run --project src/DefyMma.Cli -- career --seed 3

# Play: scout youth camps and recruit kids (type help inside)
dotnet run --project src/DefyMma.Cli -- play
dotnet run --project src/DefyMma.Cli -- play --debug    # also shows hidden truth, for testing

# Watch a first pro season on autopilot: negotiating, booking, fight nights, money
dotnet run --project src/DefyMma.Cli -- season-demo

# Balance check: an autopilot owner plays 3 seasons on 8 seeds and reports money, reputation and the inbox
dotnet run --project src/DefyMma.Cli -c Release -- balance --years 3 --count 8
dotnet run --project src/DefyMma.Cli -c Release -- balance --lean    # an owner who skips the extras (belts, gyms)

# Watch rival promotions run the sport for three years: rankings, poaching, bidding wars
dotnet run --project src/DefyMma.Cli -- world-demo --years 3

# Watch the opening months played on autopilot
dotnet run --project src/DefyMma.Cli -- scout-demo --seed 4

# Tests
dotnet test
```

Sample fighters live in `data/fighters.json`. Edit ratings there to see how fights change.

## Fighters are people

Every fighter has a persona on top of the numbers: a nickname, hometown, the gym they came up in,
a plain-words fighting style ("Pressure boxer who fades late"), a short bio, a walkout song, a
celebration and a catchphrase. Personality traits drive behavior: showmen call people out and won't
sit on the prelims, hotheads fight angry and walk out of talks, loyal fighters take less to stay and
want to fight at home, mercenaries follow the money, party animals show up out of shape, quiet
grinders take any fight. Fighters on your roster have a mood toward you (happy, content, restless,
bitter) built from how you treat them, and they remember snubs, refused raises and broken promises.
Teammates become friends (who won't fight each other) or enemies. Every fight writes a career
timeline that the press and callouts quote back, big finishes go viral, and life events (a new baby,
legal trouble, a beef that starts online, wanting to fight at home) land in the inbox. All of it uses
its own random streams (`Fighters/Persona.cs`, `Game/GameWorld.People.cs`); on fight night it only
nudges a copy of the ratings through `FightMind`.

## Play it in the browser

`src/DefyMma.Web` compiles the sim core to WebAssembly, so the whole game runs in a web page with no
server. `Api.cs` is a thin JSON layer over `GameWorld`; `wwwroot/index.html` is the UI (HQ, scouts,
camps, prospects, roster, free agents, rankings, fight nights, live fight viewer, stories and press).
Screens are grouped into six hubs (HQ, Fight night, Fighters, Scouting, The sport, Business), each
with a tab strip across the top, and the menu lists the same six.
Saves live in the browser's local storage as the world seed plus the list of actions taken, and
load by replaying them, which works because the sim is deterministic. Saves survive updates: a save
from an older version is replayed on the new engine, actions that can't happen any more are skipped,
and HQ says how many carried over (results are re-simulated, so some fights come out differently).
When an API call is renamed, add an entry to `MIGRATIONS` in `index.html`.

```bash
dotnet publish src/DefyMma.Web -c Release -o dist/web
cd dist/web/wwwroot && python3 -m http.server 8000   # then open http://localhost:8000
```

No extra workloads are needed: the plain .NET 8 SDK builds it.

## Package it as an app

No game engine needed. One command builds a standalone app that runs without .NET installed:

```bash
dotnet publish src/DefyMma.Cli -c Release -r win-x64   --self-contained -p:PublishSingleFile=true -o dist/windows
dotnet publish src/DefyMma.Cli -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true -o dist/mac
dotnet publish src/DefyMma.Cli -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o dist/linux
```

## Layout

| Path | What it is |
| --- | --- |
| `src/DefyMma.Core` | The simulation. No engine code, no file IO, no wall clock. Targets netstandard2.1 and C# 9 so it drops into Unity or Godot unchanged. |
| `src/DefyMma.Cli` | Console frontend: tale of the tape, live feed, batch balance runs. |
| `src/DefyMma.Web` | Browser build: the core compiled to WebAssembly, a JSON API over it, and the web UI. |
| `tests/DefyMma.Tests` | Determinism, valid results, and balance checks. |
| `data/` | Game content as JSON: sample fighters and the regions fighters are generated from. |

## How a fight works

- A round is 60 ticks of 5 seconds. Each tick, one fighter (sometimes both) acts based on their
  ratings, game plan, position, stamina and damage.
- Positions: distance, clinch, and ground (guard, half guard, side control, mount, back).
- Head, body and leg damage are tracked separately. Head damage leads to hurt states, knockdowns,
  KOs and referee stoppages. Body damage drains the gas tank. Leg damage slows movement and
  weakens takedown defense.
- Submissions are attempted, locked, then either tapped or escaped, so near-finishes happen.
- Three judges score each round 10-9 with their own lean toward striking or grappling, which is
  where split decisions come from.
- Between rounds, each corner reads the fight and adjusts the game plan.
- The engine emits structured events. A narrator with its own random stream turns them into text,
  so changing commentary never changes outcomes. A seed replays any fight exactly.

## How fighters are made

The player never creates fighters. Everyone comes from the generator, built from `data/regions.json`:
12 regions, each with its own names, cities and the styles its gyms teach.

- **Unique.** No two fighters share a name. Each has an archetype (boxer, wrestler, jiu-jitsu,
  Muay Thai, sambo and more) that shapes which ratings can go high, plus 0 to 3 hidden traits.
- **Hidden potential.** About half the world are journeymen. Roughly 3 in 100 are gems
  (potential 82+), and about 1 in 250 is generational (90+).
- **Young and good is rare.** A normal 15-year-old is at about 40% of their ceiling. Fewer than
  1 in 100 fighters aged 20 or under is already 65+ overall, and they're nearly always real talents,
  usually early bloomers or gym rats.
- **Traits that matter.** Early and late bloomers peak at different ages. Gym rats grow faster,
  party animals slower. Iron and glass chins change how much punishment they take, and how fast
  their chin wears out over a career.

Growth runs week by week: skills climb toward the hidden ceiling fastest when young and flatten
near the peak age; body ratings come from growing up; fights teach more than the gym, especially
tough ones; every fight wears down the chin; after the peak, speed and cardio go first.

## Camps, scouts and recruiting

- **Camps.** About 35 youth camps across 12 regions, each teaching a style, with its own coaching
  quality and a hidden knack for turning up talent. Kids aged 13 to 18 train there every week and
  fight amateur bouts. Each new year the 19-year-olds leave and a new class walks in.
- **Scouts.** Hire them, send them to camps, and they file reports on a few kids a week. Better
  scouts see more kids and read them more accurately. Each has a specialty they read well, and a
  hidden lean: some oversell everyone, and a grappling scout overrates grapplers. Watching a real
  amateur bout is worth more than watching drills.
- **Fog of war.** You never see a kid's true ratings. You see ranges ("Potential: B to A+") that
  narrow with every look, plus hidden traits as your scouts spot them, and a written report.
- **Recruiting.** Kids under 19 sign development deals: a weekly stipend for first rights when they
  turn pro. Families weigh the money against what they think the kid is worth, your reputation,
  the camp they'd train at, staying near home, and promises like a title shot by 25. Mercenaries
  chase money; loyal kids hate leaving their coach. They answer within two weeks.
- **Rivals.** Three AI promotions scout and sign the best kids they can find. When you lose a
  bidding war, the game remembers who took them.

## Running a promotion

- **Contracts and agents.** Pros sign per-fight deals: show money, a win bonus, and a number of
  fights. Agents price their fighter from ability, hype, record and belts, and give a discount to
  big-name promotions. Talks go back and forth: they counter, come down a little each round, and
  have a preferred deal length (rising young fighters want short deals, veterans want security).
  Lowball them twice and they stop taking your calls for a month.
- **Booking.** Pick a venue (community hall up to stadium, unlocked by reputation), a date and a
  ticket price, then offer bouts. Rankings are Elo-based per division; belts start vacant.
- **What the fans want.** Every matchup gets a fan rating from 0 to 100, shown as bars, with the
  reasons: stars, title stakes, evenly matched, striker vs grappler, two big punchers, unbeaten
  records, bad blood from a close or controversial fight, hometown rivals. `wants` lists the
  fights fans most want from your roster.
- **Fighters have their own ideas.** Offer a bout and each fighter answers in their own words:
  they're in, they want more money (headlining, title fights, short notice, a dangerous opponent,
  or feeling underpaid), or they duck it. Front-runners protect their record and dodge the
  dangerous contender; champions make challengers earn it; clutch fighters and showmen take the
  big fights. Title shots, grudge rematches and big-money fights against stars are fights they
  ask for. Pay their demand (or most of it; mercenaries want every dollar) to close the bout.
- **Fight night money.** Gate (demand falls with ticket price, rises with the card's draw), PPV
  once your reputation reaches 45, TV rights, sponsors and merch, against purses, bonuses,
  venue, production and travel. PPV reach grows slowly in the middle and fast at the top, and
  main-event stars with real hype take PPV points (up to 15% of the PPV money each). Close and
  controversial fights build rivalries that sell the rematch.
- **Empty nights don't pay.** Tickets are sold on the card you advertised. If fights fall
  through, fans want money back: a card where nothing happens refunds the whole gate, pays no TV
  or sponsor money and costs 6 reputation; a card that loses fights refunds part of the gate
  (more if the main event goes). TV pays in full only for a real card (4 or more fights).
- **Fight week.** A week before your event, injuries are checked. If the main event falls out,
  it's a big call: promote the next bout, or pay a short-notice replacement 50% more.
- **Rest.** Fighters need 5 weeks between fights.
- **Weigh-ins.** The day before every card, everyone steps on the scale (125 lb flyweight up to
  265 heavyweight; non-title fights get a 1 lb allowance). Whether they make it depends on
  discipline: gym rats, grinders, composed and experienced fighters are strict; party animals and
  hotheads aren't, and an unhappy fighter lets things slide. A fighter's profile shows how they
  handle the scale, and the card warns you about risky cuts. A fighter who misses gives 20% of
  their purse to the opponent and loses some hype; a title fight stops being one, and a champion
  who misses is stripped. The opponent may refuse the fight (more likely if they protect their
  record or the miss is big). Missing, or making it only after a brutal cut, shows up in the
  fight: slower and worse cardio. The weigh-ins go in the press and the results.
- **Rivals.** Four AI promotions run their own cards, crown champions and sign free agents.
- **Regional leagues.** Five small feeder leagues (Northside Combat Series in the UK, Jaguar Fight
  Series in Mexico, Kodo Fight Night in Japan, Steppe Combat League in Russia, Southern Cross FC in
  Australia) run little cards every 5 to 7 weeks with young local fighters. Every few weeks a major
  buys out a feeder fighter who is winning and would improve its roster ("MOVING UP" in the news).
  Their shows only cut into your crowd when they run the same night in the same country.

## Stories and the press

- **Fight histories.** Every pro fight goes into both fighters' records: opponent, result,
  method, round, event, title stakes, and whether it was an upset. `history <name>` shows it.
- **Story arcs** start, grow and end from results, and each chapter moves hype:
  - *Rising*: a young fighter finishing people on a win streak. A loss is a reality check.
  - *Unbeaten*: a perfect record. Whoever ends it gets a big hype bump.
  - *Comeback*: knocked out. Win the next one and they're back; lose it and people ask if it's over.
  - *Reign*: a champion, with a chapter for every defense. Losing the belt starts *Redemption*.
  - *Last ride*: a veteran's final run. Two straight losses brings retirement talk.
  - *Grudge*: bad blood from a close or controversial fight, told over up to a trilogy.
  - *Homegrown*: a kid you found in a camp, from their pro debut to a title.
- **The press.** Fight week brings a preview with betting odds, the matchup, the history between
  them and fan interest, plus a press conference where fighters talk in character (showmen trash
  talk and can start a face-off scuffle that builds heat). After the fight there's a write-up
  with the numbers. Winners call people out from the cage, and the fighter they called out
  becomes the fight they want next.
- **Stories sell.** Grudges, callouts, comebacks, reigns and homegrown stars all raise the fan
  rating, which raises the gate and PPV.
- Commands: `stories [all]`, `press`, `read <#>`, `history <name>`.

## Starting from nothing, belts and gyms

- **A real start-up.** A new game gives you no fighters and no belts: just you, two scouts, and
  $350,000 from your investor, Rubio. Build a roster from free agency (`fa`, `sign`), and
  remember that a new promotion's name doesn't impress agents yet.
- **Belts.** Title belts come from the World Combat Sanctioning Council (WCSC). Each division's
  belt is bought once and is yours forever, priced from $40,000 (flyweight) to $90,000
  (heavyweight). You can't book a title fight in a division until you own its belt. `belts`,
  `buybelt <class>`.
- **Gym sponsorships.** Put weekly money into a gym (`gyms`, `sponsor <gym> <$/week>`). Paying the
  going rate builds the relationship toward "close"; paying more gets you to "family". It fades
  if you stop.
  - *Friendly*: the head coach tips you off about their best kid and gives you a free scouting look.
  - Families of kids at sponsored gyms are more open to your offers.
  - *Close*: at graduation the gym steers its best unsigned graduate to you on a rookie contract.
  - *Family*: the gym sends you a pro-ready fighter every few months, who'll sign with you for
    about 20% less than they'd ask anyone else (`referrals`).
  - Rival promotions have gyms of their own, and you can see who's close to whom.

## Building a card

- **Dates and names.** Book an event on an exact date (`book Y1W14 2 40`, or a number of weeks
  out) and name it (`name DEFY 3: Bad Blood`). You can move it later (`date`), but bouts whose
  fighters can't make the new date get flagged, and moving inside the last 3 weeks annoys fans.
  Change the venue or prices, or cancel it (late cancellations cost reputation and the deposit).
  `events` lists your booked cards and `event <#>` picks which one you're working on.
- **The card.** Up to 14 bouts: a main card of up to 6, then prelims and early prelims. The top bout
  is the main event. Reorder with `move`, shift between sections with `segment`, and set 3 or 5
  rounds with `rounds` (title fights are always 5). The main card sells the tickets and PPV;
  prelims add a little TV and sponsor money. Stars don't like being put on the prelims: they ask
  for more money or turn it down.
- **Purses.** Each fighter's contract is the floor. `purse <bout #> a|b <show> <win>` pays more
  for a particular fight.
- **Night bonuses.** Set the Fight of the Night bonus (paid to both fighters) and the
  Performance of the Night bonus and how many to award, 0 to 4 (`bonuses 20000 10000 2`).
  Bonuses that are big next to a fighter's purse make them push the pace and chase the finish,
  and generous bonuses make fighters less likely to demand extra money.

## A living world

- **Rival promotions**, each with its own role, money and schedule:
  - *Monarch Fighting Championship (MFC)*: the giant. Best roster, biggest cards, deepest pockets, a card every 2 to 3 weeks.
  - *Bastion Fight League (BFL)*: the established number two.
  - *Zenith Championship (ZEN)*: Asia's powerhouse, based in Thailand.
  - *Liga Guerreiro (LGR)*: a tough regional league whose best fighters get bought by bigger ones.
- **The sport moves without you.** Rivals book and run their own cards, crown and lose champions,
  and fill vacant belts. `world <class>` shows rankings across every promotion, and `p4p` shows
  the pound-for-pound list. Fans care more about world top-5 fighters.
- **Contract watch and bidding wars.** When a deal runs out there are 6 weeks of bidding. The home
  promotion may try to keep them, and anyone who needs them bids. Good free agents get a 2-week
  bidding window. Agents weigh the money against the promotion's name, so a small promotion has
  to pay more. Loyal fighters lean toward staying, mercenaries follow the money, and contenders
  want to be where the best fights are. `market` shows who's available, the best bid, and when
  bidding closes. Bid with `sign`.
- **They come for yours too.** If your fighter's deal ends and you don't re-sign them, the
  best rival bid takes them.
- **Buyouts.** `buyout <name>` prices a fighter still under contract with a rival. You pay the
  fee and their agent still has to accept your terms. Champions aren't for sale, and the giant
  won't sell its top 5.
- `world-demo --years 3` fast-forwards the sport so you can watch it move.

## Money is tight, the sport fights back

- **Running costs.** Every week you pay office overhead ($1,000 plus $100 per fighter on the
  roster) on top of scouts, coaches and gym sponsorships. Every event pays commission medicals
  ($500 per fighter) and the sanctioning fee ($2,500 plus 3% of title-fight purses). Each year the
  WCSC bills 10% of each belt's price to keep it sanctioned.
- **You have to prove the business first.** TV and sponsors only call once you've shown you can
  sell. They look at your reputation, how many real cards you've held (4 or more fights that
  actually happened), your total ticket and PPV money, and your biggest crowd. The Business page
  shows each threshold and how close you are, and the news says when a new tier unlocks.

  | Deal | Reputation | Real cards | Ticket + PPV money | Biggest crowd |
  |---|---|---|---|---|
  | Local sponsors (supplements, apparel) | - | 1 | - | 600 |
  | Drinks sponsors (energy drinks, beer) | - | 3 | $150,000 | 1,200 |
  | National sponsors (phones, sportsbooks) | 35 | 6 | $500,000 | 2,500 |
  | Big-money sponsors (trucks) | 45 | 10 | $1,500,000 | 4,000 |
  | Regional TV | 22 | 4 | $200,000 | 1,300 |
  | National TV | 55 | 10 | $2,000,000 | 6,000 |
  | Global streamer | 75 | 18 | $8,000,000 | 14,000 |

- **No TV money until you earn it.** Without a TV deal your events only stream, for a few thousand
  dollars (more for a card people want to see). Each TV deal runs a year and needs a minimum
  number of real cards, or they walk and it hurts your name. You can sign or hold out for more
  (they might walk).
- **Promotion sponsors.** Brands offer money per event for a few events, plus a signing bonus.
  Some want a condition every time: a venue at least 70% full, a title fight, or PPV. Even
  without one, a card with fewer than 3 fights pays them nothing and counts as a strike. Miss
  twice and they pull out. Walk-up banner money from local businesses also waits until local
  brands will talk to you. `sponsors`.
- **Rubio and going broke.** Go into the red and Rubio offers one bailout: $150,000 now for
  $225,000 back, taken from half of every event's profit. Stay in the red for 10 weeks, or go
  $300,000 under, and it's over: bankrupt, game over. Rubio checks in every quarter.
- **Belt prestige.** A belt's prestige grows with good title fights and fades when it sits idle.
  A new belt adds 25% to a title fight's draw; a legendary one adds up to 75%.
- **Rivals react.** They circle your rising stars late in their deals (extend now or face a 20%
  higher rival bid when it ends), move their cards onto your dates (smaller crowd, fewer PPV
  buys), bid on free agents you've been haggling with, and try to buy your best gym sponsorships
  out from under you.
- **Road shows.** At reputation 35, take an event to another region (`region <country>`). Locals
  turn out when their own fighters are on the main card; travel costs more.

## Coaches, game plans and corners

- **Coaches.** Every gym has 2 or 3 coaches, each with a training skill, a corner (tactics) rating,
  a specialty and room for a few fighters. A fighter's coach decides how fast they improve and what
  they work on. Hire up to 4 coaches onto your own staff (`coaches`, `hirecoach`), or send fighters
  to a gym's coach for half that coach's salary once the gym is at least friendly with you
  (`assign <fighter> to <coach>`). Coaches whose fighters win titles get famous, and a gym with a
  famous coach is an easier sell to recruits.
- **Game plans.** For each bout, pick a plan for either fighter: natural, pressure, counter,
  wrestle, keep it standing, or submissions (`plan <bout #> a|b <style>`).
- **Corner strategy.** Tell the corner what to do between rounds: adapt (read the fight), stay
  the course, protect the lead (slow down when ahead), or chase the finish (push when behind).
  A weak corner gives generic advice no matter what you ask.

## Careers end

- **Injuries in training.** Any week a fighter can get hurt in camp. Most are minor (2 to 8
  weeks); some are serious (3 to 7 months), cost speed and cardio, and add to career wear. If
  a booked fighter gets hurt, you choose: pull them, or let them fight hurt if it's minor (they
  may pull out in fight week anyway).
- **Retirement.** Every quarter, fighters may retire. The risk climbs with age (sharply after 35,
  certain at 42), accumulated damage, serious injuries, losing streaks and fading skills.
  Champions and big earners hang on longer. Belts are vacated and storylines close. `retired`.
- **Retired fighters coach.** Smart, experienced fighters often start coaching after they retire,
  and former champions start out with some fame.

## The inbox and long-term goals

- **Fewer, bigger calls.** Your `inbox` holds the decisions that matter: sponsor and TV offers, the
  investor, a rival tampering with a star, a gym being courted, a hurt fighter on a card, a raise, an
  elite camp (five ratings up 2 each). Only the ones that can make or break you are marked *Big
  call*: a TV deal, the bailout, a gym being bought out, an injured main event or fighter, a raise,
  and tampering with a champion or world top-5 fighter. Life events (a new baby, a fight at home)
  come at most every 8 weeks. In the browser, *Skip 4 weeks* stops early when a new decision lands. A quiet stretch can bring one more, at most every five weeks,
  such as how to sell your next main event (a heated build adds hype and bad blood but can blow up).
  The browser marks each one *Big call* or *Minor*. Answer with `decide <#> <option>`; unanswered
  ones take a default when they run out.
- **Goals.** `goals` lists the long game: opening night, crowning a champion, a sell-out, a TV
  deal, four belts, an arena show, 100,000 PPV buys, a world top-5 fighter, events in three
  regions, $1,000,000 in the bank, and finally passing Monarch's reputation. Each pays a reward.

## Why it went that way, and fight-night drama

- **Every result explains itself.** Under each bout (`results` in the console, Last results in the
  browser) you see what the game plans and corners actually did, from the fight's own numbers:
  "Wrestle plan: 4 of 10 takedowns and 9:05 of control. It worked." or "Corner (Chase the finish)
  after round 2: their share of the action up 9 points in round 3." Lines are marked as working, backfiring or neutral.
  `watch` and the browser replay add the coach: their grades, and how much the fighter has improved
  since joining them. Plans matter: a grappler on a wrestle plan wins about 74% against a
  comparable striker, and about 49% if told to keep it standing.
- **Momentum.** A meter swings with every big shot, knockdown, takedown and near submission, and
  shows under the clock in the browser replay (and at each round's end in `watch`). Big turnarounds
  are called out as momentum swings.
- **Highlights and the crowd.** Each bout gets a highlight reel and an excitement score out of 100,
  which also decides Fight of the Night. The crowd reacts: the building erupts for knockdowns, boos
  stalling, waits on the scorecards, and chants for hometown fighters.
- The drama layer reads the fight after it happens and never touches the fight's random stream, so
  it can't change a result.
- **Fight night plays live.** When Next week reaches your card, the calendar stops and the
  broadcast opens: the card from the first prelim to the main event, each bout's weigh-in, then
  each fight in the live viewer with gas, damage, position, momentum, corner calls and the crowd.
  Watch at live or fast speed, jump to the result, move on to the next fight, or skip straight to
  the results. Gas, damage and position are recorded on the player's cards only, and reading them
  doesn't touch the fight's random stream.

## Balance

`balance` runs an autopilot owner through whole seasons on several seeds. It plays fair through the
public API: signs cheap free agents, books a card every five weeks at the most profitable venue and
price, pays reasonable demands, re-signs good fighters and takes sponsor and TV money. Current
numbers over 16 seeds and 3 seasons:

| Owner | Needed the bailout | Bankrupt | Bank after year 1 | After year 3 (survivors) |
| --- | --- | --- | --- | --- |
| Invests (4 belts, a gym) | 6 of 16 | 3 | $14k to $1.2M | $54k to $19M |
| Lean (1 belt, no gym) | 3 of 16 | 3 | $108k to $720k | $90k to $4.4M |

Results swing a lot from world to world: one star or one bad injury changes a run, and a
different set of 16 seeds has given anywhere from 3 to 7 bankruptcies.

Year 1 is meant to hurt now. Sponsors and TV only call once you've proved you can sell, so the
first few hall shows usually lose money and live off the gate. Money grows once regional TV and
drinks sponsors land, and pay-per-view takes off past reputation 50, with the stars taking their
points. The autopilot prices every card for profit but books blindly, so a player who builds
cards around draws should do better, and one who books empty nights will go broke. Fame has a
ceiling: a fighter's hype drifts down toward what their promotion's audience supports (40 plus
0.6 times its reputation).

## Roadmap

1. ~~Fight engine, live feed, tale of the tape~~
2. ~~Fighter generation, attributes and growth over a career~~
3. ~~Training camps, scouts with fuzzy reports, recruiting kids~~
4. ~~Promotion: booking cards, rankings, money, contracts, negotiations, fan demand~~
5. ~~Story arcs, rivalries and generated press~~
6. ~~A living world: rival promotions, world rankings, bidding wars, buyouts~~
7. ~~Card building: dates, main card and prelims, bout order, purses, night bonuses~~
8. ~~Start from nothing, buy belts, sponsor gyms~~
9. ~~Tight money, sponsors and TV deals, coaches, game plans, retirement, the inbox, goals~~
10. ~~Balance and clarity pass: tuned economy, fewer bigger decisions, fight breakdowns, momentum and crowd, onboarding stages, save migration~~
