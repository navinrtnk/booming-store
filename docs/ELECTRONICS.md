# Showroom gameplay

## Starting and building

New shops start in the [neighborhood scenario](NEIGHBORHOOD.md). Earlier saves retain the original 12 × 10 m lot and economy. Game → New neighborhood shop archives the outgoing store before opening the new one.

Place checkout counters and a supply cabinet from Displays, then shelving and merchandise. TV shelving has decks at 0.28 m and 1.28 m; electronics shelving supports 0.25 m, 0.85 m and 1.45 m. B or Shelf deck cycles the chosen deck while placing products. Two-deck racks map selection three to their upper deck. Products that would intersect the deck above are rejected. Moving/rotating shelves carries supported items. The placement outline checks bounds, supports, footprints and walls. Catalog pictures are cached renders of actual game models.

TVs range from 32-inch HD through 43-inch 4K, 55-inch QLED, 65-inch OLED and 75-inch cinema OLED, with increasing size, features and pricing. Computers include two laptop tiers and a console; audio includes a speaker, soundbar and headphones. Products are fictional. Older boutique objects remain supported in saved stores.

Layout changes need a closed shop with no customers or active deliveries. Neighborhood shelf prices can change during trading. Each placement is one visible unit. Click empty outlines for owner restocking, or assign restockers to refill them. Wholesale is charged once at cabinet collection. Workers claim distinct items, give shoppers room at displays, and take turns at the supply cabinet. Idle restockers head back near the cabinet after placing a unit and leave the pickup area and checkout lanes clear. They approach its front, open the doors, collect a carton, and carry it to the display. Blocked targets receive a shared retry cooldown. Buffered returns take priority when a clear, unclaimed spot becomes empty.

## Time, traffic and reputation

The continuous 24-hour clock begins at 09:00. One store hour is 120 active simulation seconds. Slow (0.6×) is the default and gives you 3 minutes 20 seconds per store hour. Medium (1×) takes 2 minutes and Fast (2×) takes 1 minute. Choose any pace using the three arrows in the top bar or 4/5/6. Space resumes the last selected pace after a pause. Time advances while running, including closed hours. Pause stops it. No clock time or wages accrue while the application is closed.

Select **Skip to 7 AM** from the bottom bar or Game menu, or press **N**, after closing, clearing customers, clocking out staff and finishing any owner restock. This advances to the next 07:00 and saves, with the doors still closed and the same pause or speed setting. Passing midnight applies the usual $300 rent. The rival showrooms open at 09:00 and keep their settled sales history.

Morning traffic is lighter; afternoons and evenings are busiest. Overnight, 22:00–06:00, demand is roughly one fifteenth of evening demand at the same reputation. At most three customers visit the neighborhood shop at once. Older stores can have up to six. Entrance clearance prevents bursts. Reputation uses the last 20 departures: Happy contributes 1, Neutral 0.5, Disappointed 0; a new store starts at 50%. All-happy reputation has three times the arrival demand of all-disappointed reputation at the same hour.

Roughly 86% of visitors plan one item, 12% up to two, and 2% up to three. Availability and buying decisions may shorten a basket. Displays empty immediately at pickup; each unpaid basket is independent of replacements. One checkout settles the basket at its agreed line-item prices. Units sold and transactions are separate totals.

Customer morale uses real active queue seconds, independent of game speed. The bar starts draining after 60 seconds. Shoppers turn Neutral at 90 seconds, show a Leaving soon warning at 150 seconds, and abandon the line at 180 seconds. You can still check them out during that warning. Payment itself does not add queue time. Disappointed visitors leave unpaid and return their basket units as USED at wholesale cost. Occupied displays and paid deliveries are protected; returns wait in buffered stock. Fresh replacements restore normal retail prices. An assistant can briefly reassure a guest who is browsing, waiting for stock, or in line.

## Showroom finishes and lighting

Warm plaster, navy lower walls and champagne trim frame the showroom. Choose smoked oak, pearl marble or noir marble from the **Build** menu. Existing floor indices still load. The ten finish swatches include Midnight, Petrol, Garnet and Champagne. The showroom uses the existing high-resolution material maps with mipmaps and world-aligned floor mapping so the grain and veining continue across tiles. The store clock shifts daylight through warmer afternoon tones and cooler night fill while the interior lights stay on.

## Two checkout registers

Build up to two counters. Select a counter to open/close it or send the owner to work there. Its OPEN/CLOSED sign reflects its state. The tablet faces the cashier, who taps the screen during payment. Open, unmanned counters can attract lines, but payment requires a cashier behind the counter.

Opening a second register transfers the first waiting customer to it, then splits the remaining waiters evenly. A customer already paying stays put. Closing a register merges its waiters into the remaining open line; closing both sends them to a holding area. Changing lines preserves queue age and baskets.

The owner and summoned Cashier employees open their stations automatically upon arrival. Cashiers claim different registers and can serve simultaneously. Manual closure stays closed while a cashier remains there; an in-progress payment finishes while other waiters merge. Leaving or clocking out closes the station. An extra cashier waits when both stations are occupied. Keep customer approaches, line positions and cashier work spots clear.

## Employees and pay

Staff hires up to three employees. Sales hires pay for Level 1 training up front. Use the labeled assignment button to cycle Restocking, Sales and Cashier when no delivery/payment is active. Hires start off shift. Summon/clock in creates their actor and starts pay. Dismiss/clock out removes them after a current delivery/payment finishes. Fire permanently removes the roster member, refunds undelivered paid stock and settles wages. An interrupted unpaid shopper requeues with their basket.

Multiple employees can share a role. Staff wear each store's coordinated business-casual uniform and keep their appearance across shifts and saves. The 50 shoppers can revisit, while employee models stay reserved for staff. Restockers watch the sales floor from near the supply cabinet. Sales staff walk the floor and briefly greet shoppers when they are free. Cashiers coordinate registers. Customers step aside for staff and the owner when there is room. Employees walk faster than customers, and the unpaid owner has the briskest pace. Age, fitness, and build give shoppers individual walking speeds.

Pay is $240 per store hour. Completed 15-minute blocks cost $60 while on shift. Clock-out rounds the whole shift to the nearest 15 minutes, half-way up, and charges only the remaining difference. A seven-minute shift costs $0; eight minutes costs $60. Off-shift time costs nothing. Saved worked time and paid blocks prevent duplicate billing. Cash shortages become wages owed, paid from later income; cash never goes negative. Staff and the cash tooltip show wage/owed totals. Net profit subtracts wages and training; session sales reset on reopening.

Sales training costs $1,000 per level, through Level 5. Employees retain their training when reassigned. Prior saves with active Sales employees include Level 1. Basic assistants answer questions and reassure guests. Reassurance removes some accumulated wait and pauses further morale loss for six active seconds. Each guest accepts at most two conversations per visit. Levels 2–5 can help a shopper accept a modest premium over a rival price, with stronger results when the shopper is happy.

Click a shopper for owner actions. **Chat about the shop** reassures them once per visit. **Offer 5% off one item** helps morale and gives them a personal price on one item they are considering or already carrying. The offer preserves the sticker price and never discounts below paid wholesale cost. Owner conversations fit between payments and deliveries.

## Store overview

Open **Overview** or press **O** for the shop's revenue, checkouts, units sold, and profits. Day, Week, and Month follow the store clock. Day rolls over at midnight, Week uses seven days, and Month uses 30 days. The arrows browse completed periods as well as the current one.

Gross profit subtracts the wholesale cost of sold goods. Net profit also includes wage expense, building rent, training, net construction and fixture costs, and losses on removed stock. Cash flow shows the actual money received and spent, including merchandise purchases, restocking, refunds, and wage payments. Wages earned and wages paid can fall in different periods. Opening and closing the doors does not start a new report day. Building rent is $300 per in-game day. At midnight, rent is counted against the day that just ended. The cash payment appears on the day it is made. Rent accrues while the in-game clock is running, even if the shop is closed. Unpaid balances are paid from later cash. Existing saves get their first bill at the next midnight.

Existing saves retain lifetime totals. The dated report starts recording activity on the in-game date when the save is first loaded with this version.

## Saving and controls

Game/F5 saves user://store.json and a previous-good .bak. Autosave runs every active real minute, at store closing and on normal application exit. Saves include layout and deck positions, prices, stock/returns, finances, clock/reputation, employee roles/positions/shifts, paid wage blocks, register signs/claims and paid deliveries. Open/closed state is restored. Unpaid baskets return to stock/buffered returns in a separate snapshot; live carts are untouched by saving. Transient customers are not recreated on load. Schemas 1–5 migrate to schema 6.

New Store and archive restoration archive the outgoing session first. Game lists the ten newest archives; older files remain in the user save folder's archives directory. Saves and preferences are outside Git. F9 loads immediately; menu loading asks for confirmation.

Click floor or I/J/K/L moves the owner. She finishes an atomic customer/delivery before following the newest command. C chooses a free checkout; waiting customers never take over her movement. Tab/UI hides side and bottom panels while retaining the top bar. Catalog and Details can also collapse individually. F11/Alt+Enter toggles fullscreen. F follows, 1/2/3 choose views, arrows/Q/E orbit, WASD pans, wheel/+/- zooms, Home resets, R rotates, Esc cancels and Space pauses. M mutes. Game → Audio settings sets bus levels. F12 saves a screenshot. Characters use individual walking paces and stride lengths, with ankle roll and upper-body counter-swing. The owner walks briskly and picks up speed faster than the shoppers, including in Slow mode.

There is no tax, character-needs simulation, multiplayer, external model import, mod loader or expandable lot. Traffic/pricing/staffing are prototype balance. Unusual layouts and other GPUs need wider playtesting.
