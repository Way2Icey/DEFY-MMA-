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

# Watch the opening months played on autopilot
dotnet run --project src/DefyMma.Cli -- scout-demo --seed 4

# Tests
dotnet test
```

Sample fighters live in `data/fighters.json`. Edit ratings there to see how fights change.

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

## Roadmap

1. ~~Fight engine, live feed, tale of the tape~~
2. ~~Fighter generation, attributes and growth over a career~~
3. ~~Training camps, scouts with fuzzy reports, recruiting kids~~
4. Promotion: booking cards, rankings, money, contracts
5. Story arcs, rivalries and generated press
