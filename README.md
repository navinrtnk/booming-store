# Booming Store

A customizable 3D retail management game built with **Godot 4.7.2 .NET and C#**.

**Original project by [Navin Ratnayake (@navinrtnk)](https://github.com/navinrtnk).** Copyright © 2026 Navin Ratnayake. [Rights and licensing](LICENSE).

![The starter shop between its electronics and furniture rivals](docs/store-overview.png)

Start with $5,000, one display table, and two established neighbors. Sell tiered electronics, furniture, or both. Compare exact-model prices and wholesale costs in the pictured catalog, then track sales by model and brand to earn supplier discounts. Build multi-level displays, restock one item at a time, and hire up to three employees to restock, sell, or run either of two registers. Shoppers look for matching stock and can wait for a replacement. Sales staff can earn five paid training levels, and employees cost $240 per store hour. Building rent is $300 per in-game day. Traffic follows the store clock and customer reputation. Both rival shops have staffed counters, browsing shoppers, and visible checkouts that count toward their sales. Saves preserve your layout, staff, finances, and market progress.

Install **Godot 4.7.2 .NET**, **.NET 8 SDK** and **Git LFS**. Clone with LFS assets, open `project.godot`, build, and press **F5**. On Windows, `./scripts/run.ps1` builds and launches; `-Test` runs unit/headless checks and `-Export` creates a versioned Windows ZIP. Extract the entire ZIP before running `BoomingStore.exe`.

If Windows blocks scripts on the WSL share, run `pwsh -NoProfile -ExecutionPolicy Bypass -File ./scripts/run.ps1` for this invocation.

The showroom uses smoked oak, pearl and noir marble, ten finish swatches and lighting that changes with the store clock.

Use **Overview** or **O** for day, week, and month finances. **Rivals** lists neighborhood sales by model and brand. Use **Game** for save/load, archives and a new neighborhood shop. **Staff** hires, assigns, summons, clocks out and fires employees. **B** cycles shelf decks while placing goods. Click floor or use **I/J/K/L** to move the owner. **C** mans a free register; select a counter to open/close it or work there. **Tab** hides side and bottom panels; Catalog and Details also collapse individually. **F11 / Alt+Enter** toggles fullscreen. **Arrows/Q/E** orbit, **WASD** pans, **wheel/+/-** zooms, **1/2/3** choose shop, owner and neighborhood views, **F** follows, **Home** resets. **R** rotates; **Esc** cancels; **4/5/6** or the top arrows select Slow, Medium or Fast. **Space** pauses and resumes; **F5/F9** save/load; **M** mutes; **Ctrl+Z/Y** undo/redo; **F12** captures a screenshot.

**Build** holds the layout tools. **Skip to 7 AM** or **N** advances and saves once the store is closed, shoppers have left, staff are off shift, and the owner has finished restocking. **News** keeps alerts about rival prices, shoppers, assortment, and staff training.

See [neighborhood competition](docs/NEIGHBORHOOD.md), [showroom gameplay](docs/ELECTRONICS.md), [development](docs/DEVELOPMENT.md), [tests](Tests/README.md) and [asset credits](THIRD_PARTY_NOTICES.md).
