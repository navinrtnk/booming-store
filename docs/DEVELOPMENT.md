# Development

## Runtime and layout

- `StoreGame.cs`: coordinates editing, rendering and the shop lifecycle.
- `StoreData.cs`: catalog, versioned save DTOs and validation.
- `StoreLayout.cs`: placement clearance and supported-object transforms.
- `ShopNavigation.cs` checks swept footprints and doorway clearance, caches connected regions, and finds any-angle Theta* routes on a quarter-metre grid.
- `StoreTrading.cs`: stock reservations, agreed prices and settled payments.
- `StoreHistory.cs`: bounded undo/redo snapshots.
- `StorePersistence.cs`: validated saves and recovery from the last good backup.
- `Shopper.cs`: customer browsing, checkout and departure state machine.
- `PersonActor.cs`: shared skinned person, route following, gestures and carrying.
- `PersonPose.cs` handles idle posture, wrist orientation and two-bone arm solving.
- `PersonExpression.cs` blends social gestures and reactions by temperament.
- `PersonVoice.cs`: per-character speech timing, spatial playback and mouth-envelope sampling.
- `StoreAudio.cs`: bounded spatial effects, character voices, music and pause/ducking.
- `GamePreferences.cs`: local fullscreen/audio preferences, separate from store saves.
- `Shopkeeper.cs`: one playable owner, physical restocking, checkout and task-boundary command priority.
- `KeeperCommand.cs`: the newest pending instruction persisted with the store.
- `RestockOrders.cs`: one-item replacement queue, collection payment, delivery and refund.
- `ShopperMotion.cs`: distance-driven foot trajectories, two-bone leg solving and collision-checked corner rounding.
- `CustomerArrivals.cs`: quiet opening interval, varied arrivals and entrance/capacity backpressure.
- `StoreVisuals.cs`: reusable materials, original furniture, floors, walls and surroundings.
- `Geometry.cs`: attributed MIT mesh helpers adapted from Bartender Specialogist.
- `StoreCamera.cs`: keyboard/mouse views, follow mode, orbit, pan, zoom and ray projection.
- `StoreHud.cs`: native Godot interface and contextual inspector.

Use Godot 4.7.2 .NET with .NET 8 SDK. `dotnet build` treats warnings as errors. `scripts/run.ps1` discovers `GODOT_BIN`, a PATH installation, or optional portable tools under `%LOCALAPPDATA%/BoomingStore/Tools` and the existing Bartender tool directory. No engine or SDK is checked into Git.

Forward+ is the visual target. Screenshots and primary visual review use Forward+. Use `-Compatibility` for troubleshooting. The Windows export is self-contained with .NET runtime files. Export templates matching the engine version must be installed. `VERSION`, project metadata and export metadata are currently 0.2.12.

## Source control

The public source repository is `https://github.com/navinrtnk/booming-store`, with `main` as the default branch. The owner controls commits and publishing; make commits or pushes only when explicitly requested. Keep the root rights notice and third-party licenses intact. A public repository does not change the project's proprietary licensing terms.

Git LFS tracks `.glb`, `.png`, `.jpg` and `.wav`. Install Git LFS and run `git lfs install --local` on a new checkout. Clone with LFS enabled or run `git lfs pull` to obtain binary assets. Builds, caches and downloaded development inputs are ignored. Nothing is staged automatically.

Keep retired assets in `.retired-assets/` when removing them from active use. This recoverable local folder is ignored by Git and excluded from exports; its `.gdignore` also prevents Godot imports. Preserve source/license information alongside any moved assets.

## Assets

All runtime models and textures are present in Assets. No download is required to play. Source manifests record upstream URLs and SHA-256 hashes. Read THIRD_PARTY_NOTICES.md before adding assets; a license allowing compiled game distribution may not permit public source redistribution.

To regenerate characters, use Python 3 with NumPy, SciPy and Pillow, run `python scripts/fetch_customer.py`, then `python scripts/prepare_avatars.py`. Downloaded MakeHuman inputs stay in ignored `.tools/customer-source`. The pipeline reads `Assets/Customer/cast-roster.json`, which also provides the game's character appearances. Keep staff IDs stable when editing the roster. Use `--models-only` to rebuild roster meshes and optionally add `--avatars=hazel,amor` to select specific looks. Use `--shopkeeper-only` to rebuild the owner and `--hair-textures` to regenerate the original strand textures. The owner has the only loose long hairstyle, with three tip morphs driven by walking and turning. `python scripts/fetch_materials.py` retrieves the four CC0 4K material sets. These tools are development dependencies.

## Verification policy

Run `scripts/run.ps1 -Test` for unit tests and debug-only Godot integration checks. Exports run the same checks before packaging. Tests reference the actual game rules and exercise the production controller/shopper loop, with isolated saves under `.godot/test-results`. The GitHub workflow runs this command on Windows with LFS assets. See Tests/README.md for scope and commands.

The refactor preserves the art, controls and trading behavior. Catalog lookups use an index; navigation caches connected regions and legal neighbor links per layout revision; price/color/stock changes rebuild only the affected object; the preview compares value state rather than formatting strings each frame; and speed controls restyle only when speed changes. No visual detail was removed.

Character speech scheduling is separate from skeleton animation. The audio controller preloads short cues, reuses fixed effect players, selects their channels without LINQ iterators or per-step clip-name strings, and caches bus indexes for music ducking. Speaker checks loop over the existing shoppers directly. Voice limits, cue selection, pitch variation, gesture timing and the spatial mix are preserved.

## Architectural limits

Navigation sweeps axis-aligned furniture and wall footprints with body clearance, including merchandise that overhangs displays at walking height. A 0.25 m grid supports the any-angle search, and the player entrance has a dedicated sidewalk approach. Rival routes use the same sweep against their own fixtures. Build mode is closed-store only when no delivery is in progress, so layout edits cannot invalidate active queues or stocking targets. Actor routes replan when stock changes the navigation revision.

Schema 7 adds a validated live checkpoint to the save document. Settled financial records and unpaid carts remain separate. The checkpoint uses stable visit IDs for baskets, queue order and commands that target a shopper. On load, the game restores the layout and actors, then resolves those references before advancing the simulation. Older saves keep the state they recorded. Schema 1 migrates stacked units into wholesale cash credits. Add explicit migrations when changing the schema.

## Audio preparation

`python scripts/generate_audio.py` uses an isolated development venv with kokoro-onnx 0.4.7, NumPy, SciPy and soundfile. Pinned model and voice-embedding URLs/hashes are in Assets/Audio/sources.json; downloads stay in ignored .tools/audio-source. The script creates original effects/music, fictional vocal bites and mouth envelopes. The app bundles only the resulting WAVs and JSON, with no neural inference dependency. See Assets/Audio/SOURCES.md for licenses and regeneration details.

`StoreGame.QuitCleanly` stops players and briefly lets the audio thread drain before closing, including debug scene checks. This avoids the engine's asynchronous playback references remaining alive at immediate exit. Audio settings use user://preferences.json; automated tests use .godot/test-results/preferences.json.

## Staff and pickup inventory

`EmployeeManager` coordinates up to three independent actors with persistent `EmployeeData` delivery claims. `CustomerMorale` counts unscaled queue seconds. `StoreTrading` removes units at reservation, keeps carts independent of replacement stock, and restores canceled units through buffered `ReturnedUnit` records. Live saves preserve the original reservation price, cost and courtesy discount for each basket. Returns wait for claims and person clearance. Used goods keep their normal retail price separately and sell at wholesale cost.

Movement redirects preserve travel velocity. Work-point candidates are sorted before reachability checks, avoiding full-layout searches for every candidate. Navigation stand checks no longer allocate a predicate per probe. Main-character gait and body models are unchanged.

Runtime images retain the existing TAA/MSAA rendering for stable lighting. Morale labels cache the displayed mood/level instead of rebuilding text each frame.

## Electronics architecture · 0.1.7

Product metadata defines physical dimensions and supported shelf levels. StoreLayout validates deck clearance; StoreGame selects the deck during placement. ElectronicsVisuals supplies original merchandise/rack geometry. CatalogPictures renders requested models once in an isolated SubViewport, caches ImageTextures and disables further studio rendering between requests.

StoreClock owns 24-hour time, recent-departure reputation and traffic factors. Payroll settles completed quarters and rounds final shifts; paid blocks persist and shortfalls become wage debt. Only summoned staff have worker actors. EmployeeData includes attendance, shift hours, register claims and physical delivery state. Restockers reserve distinct items and work positions.

Payroll.cs is separate from the clock/traffic policy. Employee work stages use a named enum for delivery and cashier transitions. Per-frame line-head/index queries scan the existing queue without constructing lists, and register lookup avoids sorting the catalog. Person enumeration avoids temporary concatenations/owner arrays, and empty return buffers skip placement work. Register ordering, queue fairness, prices, wage rounding and rendered assets are unchanged by this cleanup.

CheckoutCoordinator projects the global arrival-ordered queue into two register lines. Paying shoppers stay locked; waiters rebalance on opening/closure. Cashier and owner assignments exclude one another. Manual closure persists across save/load. StoreTrading supports up to three line items per basket, charges agreed prices atomically once, and keeps display replacements independent.

Schema 3 introduced the clock, payroll, attendance, reputation, register state and transaction totals. New Store and archive restoration first archive the outgoing session. Autosaves, archives and review outputs stay outside Git. See ELECTRONICS.md for the trading loop.
