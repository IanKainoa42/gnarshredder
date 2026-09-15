# Game Center Leaderboards Design

**Date:** 2026-09-15

**Status:** Approved

**Scope:** Design specification only — no Unity Game Center package installation or implementation code

## Context

- **App:** GnarShredder / Wave Lab
- **App Store Connect ID:** 6806637089
- **Bundle ID:** `com.ianrichardson.gnarshredder`
- **Platforms:** iOS, iPadOS, macOS

Game Center is enabled in App Store Connect. The goal is relaxed friend comparison with a clip-companion vibe: surfing and clipping come first, not grinding leaderboards. This spec documents the approved leaderboard design. Unity Game Center wiring is out of scope for this spec.

## Leaderboards

| Name | Leaderboard ID | Description | Type |
|------|----------------|-------------|------|
| Longest Ride | `gnarshredder.best.ride` | Peak single-wave ride time | Peak |
| Longest Barrel | `gnarshredder.best.barrel` | Peak barreled stretch on one ride | Peak |
| Most Wave Time | `gnarshredder.time.riding` | Lifetime riding time | Cumulative |
| Most Barrel Time | `gnarshredder.time.barreled` | Lifetime barreled time | Cumulative |

## Scoring Rules

### Unit and direction

- All scores are in **hundredths of a second**.
- Higher scores are better.

### Submission timing

- Scores submit after each completed ride (standing → off wave, wipe, or session end).

### Peak leaderboards

- Submit only if the current ride exceeds the stored local best.
- The local cache tracks the player's best; Game Center receives updates only when the record improves.

### Cumulative leaderboards

- Always accumulate and submit the new total after each ride.

### Local cache

- All scores cache locally first.
- Game Center submission occurs when the player is signed in.
- Offline play accumulates normally; scores sync on next sign-in.

### Clips are separate

- Sharing clips is never required to record a score.
- Clips remain an optional, independent feature.

## Out of Scope

- Achievements
- Multiplayer or turn-based play
- Clip-gated leaderboards (sharing required to post a score)
- Unity Game Center package installation
- Implementation code (this is a design spec; code follows in a later milestone)

## Relationship to Prior Specs

The Wave Lab design (`2026-08-28-wave-lab-design.md`) and first-playable surfing design (`2026-08-29-first-playable-surfing-design.md`) explicitly exclude scoring for those milestones. This spec is a forward-looking Game Center design that does not change Wave Lab physics acceptance gates or the first-playable surfing scope. Scoring implementation follows only after those milestone exit gates pass.
