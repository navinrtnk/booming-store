# Foundation checks

Character checks cover distinct visitor looks, staff appearance reuse, age and build effects on pace, staff right of way, open doorways, furniture clearance, restocker gaze, shared-product conversations, and the closed-eye smile during speech. The debug-only `--preview-cast` option captures the cast, hands and walking in an isolated session under `.tools/cast-review/`.

Crowd checks walk shoppers through occupied destinations and opposite directions in a narrow aisle. They require both routes to finish while maintaining body and fixture clearance. Hair checks inspect every imported character for a skinned body and the expected hair surfaces, textures and sway shapes. Run the debug game with `-- --preview-hair` for the owner's approval views under `.tools/owner-hair-approval/`.

Arm checks sample both sides of four production rigs while standing, walking, turning, carrying a shopping bag, performing all eight social beats, and checking out, picking up, carrying and placing stock. Run the debug game with `-- --preview-arms` to render those actions from front and side angles under `.tools/arm-review/`.

The live-save checks reload during a discounted multi-item payment, with other shoppers waiting and walking. Separate headless processes write and resume an isolated save to verify restoration on startup. The checks cover queue order, routes, morale, staff tasks, rival visitors, camera and pause state, and exactly-once settlement at the agreed price.

Finance checks cover calendar boundaries, settled sales and restocking, payroll vs. cash payments, midnight rent and arrears, layout undo/redo, old saves, and the in-game Day/Week/Month report.

Neighborhood checks run real shoppers through both rival stores while the owner is closed, verify that visible payments settle in the sales ledger, then check closing hours and save restoration. Player-shop checks cover shared front-of-display viewing, matching-stock reroutes, patience, employee reassurance, warning-driven sales help and restocker standby spots, owner conversations and one-time offers, walking through the doorway, touching the cashier-facing tablet, opening the supply cabinet, and serving two registers in parallel. Use `--preview-owner --market` for rendered neighborhood, checkout, and restocking captures in `.tools/neighborhood-review/`.

Competition checks simulate a week of price pressure, a supplier lead change, a brand withdrawal, and paid staff training. They verify that both rival ledgers reconcile independently and that sales, price decisions, and news survive saving. Scene checks exercise the 7 AM shortcut, rent across skipped nights, Build menu placement, and the animated news alert and history. Add `--morning` to the market preview to capture the updated controls and alerts.

Run `./scripts/run.ps1 -Test` on Windows with Godot 4.7.2 .NET and .NET 8. The script discovers the same tools as the normal launcher. `-Export` also requires all checks to pass before packaging. On a WSL share, use `pwsh -NoProfile -ExecutionPolicy Bypass -File ./scripts/run.ps1 -Test` if necessary.

Unit tests use xUnit and reference the actual game assembly. Run them alone with `dotnet test Tests/Unit/BoomingStore.Tests.csproj`. They cover placement clearance and supported objects, moving display contents, reservations and agreed prices, exactly-once payments, stock exhaustion and cancellation, navigation through doors and around furniture, cache invalidation, save validation, backup recovery, and bounded undo/redo.

Debug-only scene checks run the real controller and shopper state machine inside Godot with `-- --test`. They exercise price edits, undo/redo, restocking, display rotation, save/load, opening, disabled editing during trading, customer purchases, closing, reservation cleanup and financial/stock reconciliation. A deterministic random seed and bounded frame count make failures reproducible. Saves go to `.godot/test-results/store.json`; player saves are never loaded or written. A successful run prints `SCENE_CHECKS passed=...`; an assertion failure exits nonzero, and the script rejects a timeout without the marker.

Scene checks are excluded from release assemblies. Unit test sources are excluded from every game build. Logs and TRX reports are ignored under `.godot/test-results/`. The GitHub workflow runs the same verification command on Windows, including LFS asset checkout.

Walking checks sample foot planting over a stride, swing clearance, alternating legs, forward knee bend, ankle orientation, different body sizes, counter-swinging relaxed arms, rounded-corner containment and customer arrival timing. Scene checks also enforce the opening quiet period, three-guest limit and minimum browsing dwell.

For a rendered review, use a debug build and run Godot with `--fixed-fps 30 --write-movie .tools/walking-review.avi -- --preview-walk`. This opens an isolated starter shop, follows its first real customer, captures stride frames, fast-forwards the opening wait, then exits after eight seconds of the walking review. Review outputs stay in ignored `.tools/walk-review/`; this mode and all scene-check code are excluded from release assemblies.

Shopkeeper checks cover queued one-item delivery, exactly-once collection payment, cancellation refunds, insufficient cash, carrying across save/load, invalid jobs and legacy stock migration. Pose checks bound idle motion and solve arm targets. Scene checks walk the main character, switch keyboard views, verify sold meshes disappear, require explicit restock commands, and save/load during physical delivery.

For a rendered restocking review, run a debug build with `--fixed-fps 30 -- --preview-owner`. It waits for a real sale, follows the shopkeeper's collection and delivery, and captures idle, carrying, placing and overview images under ignored `.tools/owner-review/`. Add `--keep-review-open` for manual camera/input review. This mode uses isolated saves and is excluded from release builds.

Any-angle route cases check direct diagonal travel, exact destinations, swept body clearance at corners and door posts, blocked partitions, valid positions between search nodes, travel-cost approach selection and safe smoothing of shallow turns. Scene checks require one worker, verify her outfit/hair rig, and let a real checkout line form: the current customer finishes, only the newest next command runs, and other queued customers wait. A pending command survives saving during a delivery and starts when that delivery finishes. Walking redirects immediately.

Add `--capture-route` to `--preview-walk` to save every second rendered frame under ignored `.tools/route-review/` for a short 15 fps route-review clip. The viewport follows a real customer; this capture option is debug-only.

Presentation checks cover preference persistence/validation independent of finances, removal of legacy automatic checkout, bounded social gesture blending, mouth-envelope interpolation, WAV hashes/format/duration/levels, and all 20 vocal envelopes. Scene checks keep the owner away from a real waiting line before an explicit checkout command, exercise fullscreen/mute preferences in an isolated location, and confirm live arrival, checkout, stocking, voice and footstep dispatch. Native review verifies the actual fullscreen/windowed transition and Audio dialog.

Audio regression checks trigger simultaneous character reactions, enforce the two-voice limit, freeze mouth movement during pause, and saturate footstep/event channels to verify that checkout cues still play. Paused stores reject new effect playback.

Employee/morale coverage includes independent replacement/cart settlement, unpaid-cart save snapshots, at-cost returns, conflicting claims, real-time mood thresholds, live employee collection/delivery across load, sales assistance, compact UI, and a live disappointed customer's unpaid return. Added xUnit cases are in StaffAndMoraleTests.cs. On the November 8 review machine, Windows application control blocked the standalone xUnit assembly; the C# build and Godot integration suite ran independently. This restriction was not disabled.
