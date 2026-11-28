# DEFY MMA

A text-based MMA management sim. Scout kids at training camps, recruit them into your promotion,
build their story arcs and rivalries, and book the fights everyone wants to see. Fights play out
as a live play-by-play feed.

This repo is the engine-free prototype. **Milestone 1 (this code): the fight engine and live feed.**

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

# List fighters
dotnet run --project src/DefyMma.Cli -- list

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
| `data/` | Game content as JSON. |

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

## Roadmap

1. ~~Fight engine, live feed, tale of the tape~~
2. Fighter generation, attributes and growth over a career
3. Training camps, scouts with fuzzy reports, recruiting kids
4. Promotion: booking cards, rankings, money, contracts
5. Story arcs, rivalries and generated press
