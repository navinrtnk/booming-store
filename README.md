# Booming Store

Booming Store is a 3D shopkeeping game. You start with $5,000, one display table, and two bigger stores next door. Your first job is finding something you can sell at a profit.

![A shopper browsing a TV in the Booming Store showroom](docs/store-overview.png)

Start with a TV, a sofa, or a mix of both. Set your prices, lay out the shop the way you want, and work the register yourself. When a customer takes the last display unit, send the owner to fetch another. As the store gets busier, hire someone to restock, run a register, or help shoppers who are on the fence.

Check what the shops next door charge before you set your price. Sell enough of a model or brand and your supplier may offer you a better deal. Rivals watch their margins too. They can cut prices, train or hire sales staff, and drop products they can no longer sell profitably.

## Store finances

Use **Overview** to check revenue, profit, and cash flow across a day, week, or month. The report shows how much went to stock, fixtures, wages, and rent.

![Store Overview showing revenue, profit, cash flow, and a breakdown of costs](docs/screenshots/finances.png)

## Neighborhood news

An alert slides in when a rival changes prices or when a shopper finds a better deal. Open **News** to catch up on anything you missed.

![A rival price alert in the lower-right corner of the showroom](docs/screenshots/news-alert.png)

[See checkout and the news history in the screenshot gallery](docs/SCREENSHOTS.md).

## Play locally

Install **Godot 4.7.2 .NET**, the **.NET 8 SDK**, and **Git LFS**. Clone the repository with its LFS assets, open `project.godot`, and press **F5** in the Godot editor.

On Windows, `./scripts/run.ps1` builds and launches the game. Add `-Test` to run the checks or `-Export` to make a Windows ZIP. Extract the entire ZIP before running `BoomingStore.exe`. See the [development guide](docs/DEVELOPMENT.md) for setup details.

Click the floor to walk, press **C** to work a register, and click an empty display to restock it. Use **Build** to change the layout and **Tab** for a clearer view. Once the store is closed and empty, **Skip to 7 AM** advances the clock and saves. See the [gameplay guide](docs/ELECTRONICS.md) and [neighborhood guide](docs/NEIGHBORHOOD.md).

Built with Godot and C#. Original project by **Navin Ratnayake (@navinrtnk)**. Copyright © 2026 Navin Ratnayake. [Creator](https://github.com/navinrtnk) · [Rights and licensing](LICENSE) · [Asset credits](THIRD_PARTY_NOTICES.md)
