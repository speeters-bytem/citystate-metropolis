# Best practices for building the city

These notes come from one city and its player. The general rules can help in any city; the goal, the coordinates, the "rules from the player" and the experiment log belong to that city only.

Read this before planning a building round. Update it after every round (see "Keeping this file useful").

Checked against game version Early Access v1.2. Recheck the [code] rules after a game update.

Every rule says where it comes from:

- **[test]** seen in our own running city
- **[code]** read in the game's code, not yet tried
- **[guide]** from a player guide, not confirmed by us
- **[guess]** our own reasoning, still to be tested

Building types: LC / MC / UC are low, middle and high income homes; BR / AR basic and advanced shops; BO / AO offices; BI / AI industry.

## Goal

Set by the player on 2026-12-22: "aim for average on all fronts". Read as a balanced city: population, budget and traffic all reasonably good, and none of them pushed at the cost of the others.

In practice, before growing further, check all of these and work on the weakest one first. The numbers are our own starting points. [guess]

- Budget: monthly cash flow is positive and debt is not rising.
- Traffic: average `flowMean` above about 0.7, no road stuck near 0.
- Jobs: unemployment between 0 and about 5%.
- City scores (`scores` in `state.json`): none far behind the others.
- Residents: quality of life around 50 or better, population growing steadily rather than as fast as possible.

## Order of work for one round

1. Read `state.json`: demand per type, unemployment, balance, cash flow, utility load, road flow.
2. Fix shortages first, in this order: power and water, road access, jobs or homes, then the rest.
3. Zone only for types with positive demand. Add road only when the free frontage is used up.
4. Send one batch, wait at least a game month, export, compare with the expectation.
5. Write the result in the experiment log and correct the rules here.

## Demand and zoning

- Read demand per type, not the three gauges: the commercial gauge adds shops and offices together, so shops can be oversupplied while the gauge is positive. [test] Month 11: shops -28, offices +34, gauge about +9.
- A town of low income homes wants basic shops, basic offices and basic industry in about equal numbers of jobs, together about 1 job per 2 residents. Middle income residents shift that towards advanced types. [code]
- Unemployment drives growth: best at 0%, growth stops near 12%, people leave above that. Zone for jobs before homes when it climbs. [code]
- Demand is capped (homes: 100 + 5% of the residents of that class; each business type: 50 + 3% of population). Demand at its cap is wasted growth, so keep some zoned room free. [code]
- Do not zone far beyond demand: a building whose demand falls well below zero is abandoned. [code]
- Start with Low density. A lot whose smallest allowed building holds more people than the demand cap + 30 stays empty. [code] The guides report the same for a high minimum floor count. [guide]
- Give lots a low minimum and a generous maximum floor count, so they can grow when land value rises. [code]
- High income homes come from households moving up, not from people moving in. [code]
- New low density homes fill within one to two months, with about 22 residents per 3x8 lot. [test, two towns]
- A town stops growing once its homes are full: zone the next homes as soon as they are, if home demand is high. [test]
- Medium density homes (6x8 to 8x8 lots, 2 to 12 floors allowed) grew to 2 to 6 floors and 72 to 168 residents each within ten months. Zone at most three or four at a time, each group with about 1 job per 2 new residents. Eleven at once pushed unemployment from 3% to 11%. [test]
- Before homes for N people, also reserve school places for them (0.09 per resident). One 4x4 school was enough at 1,290 residents (score 35) and too small at 2,690 (score 20). [test]
- Apartment lots with a high maximum floor count keep growing: from 2 to 6 floors up to 6 to 10 floors in ten more months, 900 extra residents without zoning a home. Set `maxFloors` to the size the services can carry. [test]
- Middle income residents grew from about 160 to 875 within a year after the second hospital opened, with the high school open for two years. [test for the timing, the cause is a guess] They raise demand for advanced offices (AO) while basic shops and offices drop below zero.
- Homes fill within a month, and work follows only where lots are zoned. At 6% unemployment, 7 business lots brought it to 1% in a month and the monthly balance from +690 to +2,088. Zone work together with homes. [test]
- A new office lot can start as basic (BO) even when only advanced offices are wanted. Two such lots stayed empty for about a year, then became advanced (AO) by themselves and filled. Leave them. [test]
- Business lots stay empty while demand for their type is low or negative. Zone one of each type at a time in a small town. [test]
- Allow several income levels in one neighbourhood: school quality depends partly on the mix of the families it serves. [code]

## Roads and blocks

- Highways and footpaths cannot have lots. [code]
- A default lot is 8 cells = 48 m deep. Two rows fit back to back with exactly 96 m between road edges, so 108 m between the centre lines of 12 m roads. [test]
- Check that every road order succeeded, and that the new street is connected, before zoning along it. A street whose link was refused filled with about 480 people, who left within a month: 11 homes were abandoned. After linking it, 6 refilled in about two months and 5 had to be replaced. [test]
- Zone along a new road in the next batch, not in the same one: ten lots were refused with "No lot fits" right after the road was built, and fitted a minute later. [test]
- Leave the gap for the next link road free when zoning: an apartment row covered the end of the link at x 1144. [test]
- Zoning straight after building roads can be refused ("No lot fits", "overlaps roads"). The same orders worked in a second batch shortly after. Send roads and lots as separate batches, and repeat a refusal once before believing it. [test, cause unknown]
- Plan the width up front: the bridge cannot widen a road that has lots. [code] The guides advise 18 m where growth is expected and 12 m for quiet streets. [guide]
- Land value from the road itself: tree-lined sidewalk scores 50, grass 40, wide 20, plain 10, parking or extra lane 0. Width adds 0 for 6 m, 20 for 12 m, 40 for 18 m, 50 for 24 m. The sum is 15% of a lot's land value score. [code]
- Build road only for what is zoned next: roads cost upkeep every month, and building one costs ten months of upkeep. [code]
- Costs: 12 m (style 3) 4.40 per metre, 6 m (style 0) 3.20 per metre. [test] Other styles: `costPerMetre` and `upkeepPerMetre` under `roadStyles` in `state.json`.
- A road end less than 1 m above nearby water is refused. North of z -760 at x 610 to 790 is too low in the video city, x 790 to 970 is fine. [test]
- Use the tree-lined 18 m road (style 5, 8.60 per metre) for homes: apartments of at most 4 floors had land value 48 there, against 33 on a plain 18 m road, although the air was worse (74 against 82). [test, one comparison]
- Master plan (the player, 2026-12-22): layers from north to south between the two waters: homes, industry (z about -1000 to -1490), 200 m of offices, shops and schools (z -1490 to -1690), homes down to the water (z -1690 to about -2030, x 0 to 2000). Extend the layers west and east. No industry further south.
- Smoke: homes within 50 to 100 m of industry have air 57 on average, 150 to 200 m 82, 200 to 250 m 92, 250 m and more 96 to 99. Keep 200 m between industry and homes. [test, 230 home lots; first southern homes came out at 92 to 99]
- Roads with the `Highspeed` sidewalk (12 m style 2, 18 m style 3, 24 m style 3) cannot be zoned along. Use them for main roads, and style 5 or 6 for streets with lots. [test]
- **Set lights at every busy junction where equally wide roads meet.** By default the game puts a stop sign on all of them, and that caused nearly all our jams. Lights at 19 junctions, plus a free main direction at 4 junctions that lie too close together for lights, cost nothing. In 1.5 months the roads below 0.3 went from 13 to 5, in 7 months to 0, and the traffic score from 75 to 88 while the city grew by 3,000. [test]
- A side street that joins a `Highspeed` road always gets a stop sign and never finds a gap: give that junction lights too. [test]
- The game sets lights by itself only where four 18 m streets meet. The timing follows the traffic and can't be set. [code]
- Every 18 m street style has one car lane per direction, except `ExtraLane` (style 1, 5.60 per metre), which has two and can be zoned along. Use style 1 for busy streets. [code]
- Buses: a line costs 800 + 200 per stop + 1 per metre; 13 stops over 3.9 km cost 7,313. A 4x8 depot cost 2,710 and holds 8 buses. The game wants 1 bus per 357 m. Running 8 buses costs about 2,430 a month, which is much. [test] Stops need a pavement, so none on `Highspeed` roads. Put them on the right-hand side in driving direction. [test]
- A bus line needs three things before anyone rides. [code, tested]
  - People must choose again. New workers choose at once. People with a job rethink their trip only after 72,000 to 120,000 game ticks, 20 to 33 months of game time, and loading a city starts that clock again. `rethink_trips` (0.4) asks them now: our first line went from 0 to 172 riders in 2 months, after 12 months with none.
  - The walk must be short: |dx| + |dz| up to 400 m to the stop, and at most 480 m along the pavement, counting the whole length of the first and last road. Highway-style roads (style 3 at 18 and 24 m) have no pavement: no stops, and nobody walks along them.
  - The ride must beat the car plus a margin. A long loop in one direction is too slow for about half the trips [simulated]. Ask people when traffic flows: during the jam just after loading only 1 in 200 took the bus, later 48 in 1,068.
- One stop per road and side per line. Prefer short loops through home streets, offices and factories: 1,780 m with 8 stops cost 4,180 and about 820 a month with 2 buses, and had 78 riders within 3 months. [data]
- **When widening doesn't help, look for homes without a stop.** `rethink_trips` reports `noStopNearHome`. Two extra lines (2,767 m with 12 stops, 1,745 m with 8 stops) plus two depots cut it from 785 to 95 per 1,000 people asked, and traffic went from 63 to 84 in six months. It was back at 63 eight months later, after 4,500 more residents moved in, so buses alone don't keep up with growth. Widening four streets just before had done nothing measurable. Cost 13,542 and about 3,000 a month. [data, one city]
- **Parking.** [code]
  - A building counts its own spaces plus one per 6 m of its street front. The street part only counts with 18 or 24 m roads with trees, grass, a wide pavement or parking strips. Style 1 (extra lane) and 12 m streets give none, so widening a tree street to style 1 takes those spaces away.
  - It needs about 1 space per 12 residents or 5 to 6 workers, times the share that comes by car. So buses lower the need.
  - Too few spaces: homes lose up to 20 quality of life, businesses almost nothing. When cars do park along a street without parking strips, traffic on it drives at half speed. Streets with parking strips (18 m style 4, 24 m style 4) are never slowed.
  - Style 4 costs the same as style 1 (5.60 per metre), but has one lane each way at 18 m. Land value counts both sidewalks as 0, against 50 for trees.
  - Measured in a city of 51,000 (0.9): of 972 buildings, 64 were short of parking, and not one of the large apartment streets. Homes on style 1 streets scored 100 as well, because apartments have enough own spaces. The short ones are mostly factories, offices and shops on small lots, where it hardly matters. The real loss is on streets where cars park along the road: look at `carsParked` in `state.json`. [data]
  - So use parking strips only on streets with many parked cars and little through traffic. On z -1870 the strips cost a lane, flow fell from 0.94 to about 0.7, and nobody needed the spaces; it went back to style 1. [data]
  - There are no parking buildings. A lot can park its cars under the building (`garage` from 0.9); that costs homes, shops, offices and industry nothing extra, services 30%.
  - **Build every factory, shop and office with `garage` true.** At month 890, 53 of 236 factories were short, with 4,171 workers; 31 of them stand together on z -1432 (x -220 to 540). They have 4 to 6 floors and about 95 workers each on a 6x8 lot, with 2 to 6 spaces, where about 17 are needed. All 11 western factories on z -1432 and z -1522, built with a garage, score 100. [data]
  - The shortage costs a business at most 1.6 points of productivity (about 2% of its output). None of the 53 had closed. The street pays more: 83 cars stood along that stretch of z -1432, and parked cars halve the speed there. [code, data]
  - **Result of rebuilding 31 factories on z -1432 with a garage** (months 902 to 925, in rounds of 5, 10, 10 and 6): parked cars 88 to 1, speed 78% to 83% on the busiest part and 86% to 88% and 85% to 86% on the other two. Each round ran again after about four months. It cost 34,970, mostly the 440 to 960 for clearing a working factory. The speed gain is small, so for old factories it is only worth it on streets full of parked cars. [data]
  - Parking strips would not solve it: they add 6 spaces per lot and take a lane. Rebuilding with a garage does. [calculated]
  - Test: z -1870 x 540 to 780 from style 1 to 4, three months: quality of life of its homes 79.9 to 80.9 (part of it because three buildings moved to another street; the ones that stayed gained about 0.4, as elsewhere), flow 0.94 to 0.92. No clear effect there. [data]
- **Two narrow roads side by side: make them a one-way pair before demolishing anything.** 12 m style 7 has both lanes in one direction (start to end), fits in the place of style 3, and costs nothing extra. On z -1316 (west) and z -1432 (east) in the old factory quarter, both 12 m, all buildings stayed; mean flow of the other roads there rose (z -1432 from 0.82 to 0.97, x 1540 from 0.71 to 0.99), z -1316 itself stayed at 0.62 to 0.67, and the city went from 81 to 88 in four months. The city was already rising before that. Check first that no bus line uses them. [data]
- **A wide road only helps up to where it narrows.** After 7,000 new homes in the west the queue moved each time to the next narrow part: z -1432, then z -1870 east of x 960, then z -1316 east of x 960. Traffic went 34 to 53 to 64 after the second fix and 54 to 68 after the third. Before building homes, follow their way to work on the map and widen all of it in one batch. [data]
- **Look for a junction where one side has to give way** (`control` Yield in `inspect_junction`) at the head of a queue. Lights at (960, -1432) cleared the queue on z -1432. [data]
- **Empty plots for basic work can become skilled plots** if the land allows it: factories from 31, offices from 43, shops from 56, with 2 floors and `classes` upper. Six of seven filled within three months. [data]
- **Two 25-second averages can mislead too.** After the second tunnel they gave 49, 53 and 46 within a year; ten months together gave 48. Report a gain only from the long average. [data, months 1001 to 1023]
- **Judge traffic by an average over several months, not one reading.** The city score swings between about 50 and 75 with the hour and the day. Averaging every road over 7 months showed the lasting bottleneck, the north-south road at x 1320, which single readings had hidden. After widening it, the slowest roads elsewhere were the new limit. [data]
- **A road through the edge of town is only used if it shortens trips.** The shore road z -2062 (24 m, style 5, 2,150 m, 35,000 with its links, about 2,300 a month) stayed empty at first: people drive north to work, not along the shore. Build it when homes beside it need it, not to relieve other streets. [data]
- **Give traffic into a tunnel its own road before the crossing (idea from the player), and close the old turn.** At (540, -1316) a one-way road (12 m, style 6) leaves the main road 155 m earlier, dives under the crossing and joins the tunnel 240 m further. Drivers kept using the left turn at the lights until that link became one-way out of the tunnel (24 m, style 19). Speed on the approach went from 69% to 91-93% of free flow. Check that drivers from the other side and bus lines still get through. [data, months 1065 to 1079, short measurements]
- **Traffic out of a tunnel needs its own road too.** After the new center filled, the lights just behind the first tunnel's exit stopped everyone. A one-way road (18 m, style 10) from the exit past that crossing, together with a first bus line for the center, came before a rise of the traffic score from 50 to 58 in seven months. [data, both at once]
  - Joining a tunnel at a shallow angle is refused; end with a straight piece of about 45 m at 35 degrees. Splitting off needs its first handle about 14 m sideways. [data]
- **After making a road one-way, check the signs at its ends.** The game put stop signs at (1540, -1316), although both streams have a lane of their own there; the queue reached 400 m back over z -1200. `set_signals` with `signs` takes them away. [code, effect not measured yet]
- **Tunnel ramps in a short space.** What worked from street to full depth (22 m) in 110 m, in this order: the open ramp first, 75 to 80 m down to 14 m deep, then a covered piece of 31 to 37 m down to full depth, both 24 m style 5, because streets may climb 30% and wide highspeed roads only 20%. Give the covered piece `startHandle` and `endHandle` points with a height on the straight line between its ends, for an even slope. A ramp piece can't pass under a building, even at full depth at that spot, and full depth has to be reached before the first building. [test, month 992]
- **Fill a ditch left by a removed ramp** by laying a normal road over it and removing it again, a few metres higher each time (30, 34, 38 and 41.5 m on ground of 41.5 m). The ground follows the road, and removing it refunds the price. After that a new ramp fits there. [test]
- **Yield signs beside a highway can jam the city.** At a T-junction where the tunnel road got priority, the street with the yield sign backed up over 900 m and traffic fell from 54 to 45 in about seven months. The new districts were filling at the same time, so part of it is theirs. [data]
- **Never let traffic leaving a tunnel yield to the street it comes out on.** At (1720, -1300) the exit had a yield sign. The queue filled the whole 760 m tunnel, so nobody could merge at the other end either, and traffic fell from 72 to 35. Lights at the exit, together with priority for a relief road at the other end, brought it from 38 to 59 in six months. An exit ramp and an underpass followed, and it reached 80. If a tunnel is slow over its full length, look at its exit first. [data]
- **Ramps that worked, all one-way:** a right lane before the junction that dives under it into the tunnel (12 m style 7: this is a street, so it may climb 30%, while high-speed styles stop at 20%), an exit ramp from the tunnel mouth to the street, and a one-lane underpass for people going straight (6 m style 1), 230 m long and 10 m deep. Set the sign where they join to yield; the game chooses stop. [data]
  - Start the covered piece about 5 m below the street. At 3 m it is refused because the tube would stick out. Give all pieces handles on the straight line between their ends, for an even slope. [test]
  - Leave the main road at about 30 degrees and within 45 m, and join a tunnel at 35 degrees or more, or it counts as blocked by the road it leaves. [test]
- **What makes high incomes:** wealth above 70. For a typical middle home about 32 points come from productivity at work, 22 from the home and 5 from low taxes. Education is the largest part of productivity. Skilled jobs were only slightly more productive here (79 to 82 against 75 to 78). [code and data]
- **A tunnel gives a new through road without removing a building.** `add_road` with [x, y, z] points under the ground, a highspeed style. Under buildings the road must lie about 21 m deep (20 worked, 22 was refused halfway); a ramp may be dug 15 m deep and climb 20%, so it needs about 100 m, plus a stretch from ramp to full depth of at least 60 m. It costs three times a normal road (about 19 a metre at 24 m wide). Build the ramps last: a removed ramp leaves its ditch, and a tunnel can't pass there any more. To remove a sloping road, give `at` its height. [measured, month 772]
- **Check a new road's `bridge` in the reply before you count on it for homes.** The shore road became a bridge over low ground, and nothing can be zoned along a bridge. [measured]
- **`rethink_trips` lifts the traffic score for some months by itself.** Compare averages at least eight months after it. [measured: 84 right after it, 53 eight months later]
- **What the traffic score measures:** 100 x (travel time of all car commutes on empty roads) / (their real travel time). Only trips to work count, along the route each household has stored. Drivers keep that route for a long time, so a new road does little at first. [code]
- **After loading a save, watch traffic for two game years.** Congestion is forgotten at loading, so the score starts high, and new drivers get their next route choice only 20 to 33 months later. A real bottleneck shows after 10 to 20 months. [code, data once]
- **A game on a locked computer runs about 8 times slower.** Compare scores measured at the same speed. [data]
- **After every new road or bus line, run `rethink_trips` through all people, and repeat it about once a month.** Each pass reaches only those at home with a stop near home and work. The score went from 49 to 77 in about thirteen months, a little after nearly every pass, and stayed at 80 to 83 for the next sixteen while passes went on. Bus riders went from 12,000 to 26,000. This corrects the lesson that the gain fades: it faded when it was done once. [data, a new tunnel entrance and three new bus lines were open too]
- **Rebuilding a road removes the bus stops on it, without a message.** Widening x 780 took 2 of 9 stops from the south-western line and riders fell from 984 to 462. After any road rebuild, compare `stops` of each line in `state.json` with the number planned and lay the line again if one is missing. [data]
- **Rule from the player: revise a bus line that costs more than 2 per rider per month after a while.** Give a new line six game months, because riders come slowly. `python check.py` lists the cost per rider of each line and marks the ones to revise. Take one step at a time, and wait a few months in between:
  1. Ask people again with `rethink_trips`; that is free.
  2. Move stops that few homes or jobs are near.
  3. Make the route shorter. The number of buses follows the length (1 per 357 m), and the buses are most of the cost.
  4. Remove the line, if the traffic can take the extra cars.
- **Give the lines enough buses.** Depots limit them: a 4x8 depot holds up to 8 buses and costs only 184 a month itself; each bus about 290. With 11 of 19 wanted buses, three lines carried 1,474 people; with a third depot and all buses, 3,044 (15% of workers) five months later. No ticket income in the code. [data]
- **Ask why people don't ride.** `rethink_trips` counts who has no stop near home or work: 870 of 1,000 had none near home, so a new loop there was the fix. [data]
- A jammed three-way junction blocks all three roads. Taking out one leg, which made it a corner, and adding three links elsewhere took the traffic score from 58 to 83. [test, both together]
- A new junction needs clear distance from the next one: 13 m was refused, 28 m worked. [test]
- Several districts behind one 12 m road jam it: at about 9,500 residents the only road south from the north fell to a flow of 0.38. A ring road on the east side (3,601) helped a little, a 41 m link to the older district (309) helped most: 0.44 to 0.69 in a month and a half. Look for short missing links first. [test]
- Side roads split the main road and connect by themselves. A 12 m road fits through a gap of exactly 12 m between lots, so leave such gaps for later links. [test]
- `zone_row` fills only the road segment nearest to the point. Give one order per segment between junctions. [test]
- One 12 m road serving 19 industry lots dropped to a flow of 0.5 at 4,660 residents. Build a second route to an industry area before it passes about 12 lots. [test for the jam, guess for the number]
- A second route (18 m, 690 m long, 3,730) to the far end of the industrial road raised the flow of the jammed road from 0.5 to about 0.8 and the traffic score from 89 to 97. [test]
- Drivers choose the fastest route and avoid jams, so parallel routes help. [code] Spread traffic over a dense grid instead of one wide artery. [guide]
- Traffic: `flowMin` and `flowMean` are 1 when free and 0 when jammed. Look at a road once it drops below about 0.7. [guess]
- Travel scores are full up to 200 seconds and zero at 2000 seconds, for commuting and for deliveries. Keep homes and jobs a few minutes apart, not across the map. [code]
- Shops count for residents within 600 m; the full score needs 2,500 shop workers in that circle. [code]
- **Few large service buildings, not many small ones.** A service costs (jobs x cost per job + a fixed amount per building) x wage index each month. Per job and per building: elementary 10 + 100, high school 18 + 400, university 40 + 2,000, hospital 60 + 1,000, police 40 + 600, gas 100 + 500, pump 100 + 100, landfill 15 + 25. The wage index is productivity / 60, at least 1 (1.21 in month 337). A university with 5 jobs costs 2,639 a month, one with 9 jobs 2,845. [code, confirmed by the building's own window]
- **Expand before building new.** The Expand button (`expand_service`, 0.6) adds floors for the same price per place, without a second fixed cost: 36 more university places for about 430 a month instead of 2,845. It needs no land, only staff, and can be repeated up to the maximum height. Tested: 40 to 76 places for 18,000, and still 118 students within a month, so quality draws users. [data]
- **Right turns on red already exist.** At lights a car turning right stops for about half a second, then goes if no car or pedestrian is in its way. [code] But a car going straight on in the same lane blocks it. So on a road with two lanes each way, take the straight-on link off the right lane with `set_lanes`; then only right turns use it, and one lane is left for straight on and left. Don't do it where most cars go straight on, or on roads with one lane each way. The game has no always-green light per lane: a light belongs to the whole road. [code]
  - Test at (1720, -1560), road from the east, 60 samples before and 60 after, three months between: mean flow 0.83 to 0.88, worst point 0.31 to 0.45. The city as a whole also improved from about 50 to 59, so this is not proof. [data]
- **Rule from the player: always large roads for industry.** New industrial areas get at least two lanes each way from the start (24 m style 3, or 18 m style 1). The old quarter with 12 m streets jams, and can't be widened without removing factories. [data]
  - 24 m style 3 can't be zoned along. For a street with factories take 24 m style 1. [test]
- **Zoning along a brand-new road fails for a while** ("No lot fits", "overlaps water"). Send the zoning in a later batch. [test]
- **Test the ground before planning a district.** A road `quote` doesn't check for water, and a road end less than 1 m above water is refused. A few short test roads, removed again, show where it is wet. Don't send hundreds of quotes in one batch; it stalls the game client. [test]
- **Widen a whole street at once, not block by block.** With z -1740 and z -1870 done over their full length, traffic went from 50 to 78 in four months; it was 56 five months after that. [data]
- **Widen a jammed street by swapping it.** A home street (18 m, style 5, one lane each way) and style 1 (18 m, two lanes each way) are equally wide: `remove_road` and `add_road` on the same points in one batch, then `set_signals` on both ends, because the lanes there are new. Lots along it reconnect by themselves; nothing is demolished. It pays back 3 per m, and the street loses its trees. After five sections the traffic score went from 58 to 78 in three months, part of which is traffic settling after a load. [data]
  - A wider road (24 m in the place of 18 m) usually hits the lots. Find out first: with `remove_road` and `add_road` in one batch the old road is gone even if the new one is refused. Three shops then had no road. After the old street was laid again they reconnected by themselves at the turn of the month. Put the old road back in the next batch. [test]
- **Don't widen a street with skilled offices or shops on it without checking their land value.** After the office street x 960 to 1160 lost its trees (style 5 to 1), land value of three advanced offices fell from 39-51 to 23-34 and all three left, with 227 jobs. They need 44 to 52. [data] Empty lots along a swapped road disappear. [data]
- `python street.py X Z` lists the lots along a road that would leave if the street lost its trees. Run it before each swap. After widening x 1582 to 1720 on the office street, four offices with 475 workers are 6 points from leaving. [data]
- **A swap removes the bus stops on that road** and leaves the line with a detour. Swap all roads of a line first, then place the line again and remove the old one. [data]
- **Ask for the monthly cost before building a service** (`quote` reports `monthly` from 0.6 on). Hospitals, police, a high school and four universities, bought one by one without that, turned +6,200 a month into -2,500 twice. Removing a service refunds its full price. [data]
- The funding slider of a service scales its cost and its quality by the same percentage. [code]
- **Look at every service building and neighbourhood, not only at the city scores.** Run `python check.py` after every building step. In month 311 the city scores looked fine (education 54, health 68), while the only university had 108 students for 36 places and nine service buildings were 120% to 300% full. The player saw it before Claude did. [data]
- A service gives full quality up to 100% use and none at 200%: quality = 200 - users / places x 100. Red in the game means more than twice as many users as places. Places per worker: elementary 10, high school 12, university 4, hospital 0.5, police 300. [code]
- Users per resident: hospital 0.002 (low class), 0.003 (middle), 0.004 (upper); police 1; university 0.03, scaled from 0 at education 50 to all at 100, so its demand starts only when the city's education passes 50. [code]
- Homes pick the service with the lowest distance beyond 400 m plus how full it is, so put new capacity near the homes that lack it. [code]
- Parks made of props are the cheapest way we know to raise quality of life. 12 props (720 to place, about 310 a month) in the 16 m strip between two rows of homes took nature from 32 to 70, quality of life from 67 to 75 and land value from 56 to 62 for the 18 home lots within 120 m, at once. Within 250 m nature went from 41 to 60. Upkeep is about 26 a month per prop. [tested, month 306]
- Keep big plants on the centre line of the strip: lots are 6 m per cell, so 8 cells deep is 48 m. A strip of 16 m has no room for a path besides the plants. [tested]

## Land value, pollution and quality of life

- **No offices within 100 m of factories.** Offices at z -1527, 65 m from the factories at z -1463, have air 8 to 16 and land value 8 to 22. The game warns when land value is more than 10 below what the floors need (a minimum per building type + about 2 per floor) and the lot is abandoned after five such checks. One street further (130 m) air is 24 to 53. Homes at 245 m have 77 to 84. Give the first 100 m to pumps, landfills and depots, which don't need land value. [data, code]
- **Land value a building needs**, from the game: a minimum per type (BI, BR, LC 0; BO 10; MC 20; AI 25; AO 40; AR 50) + about 2 per floor. It leaves when it is more than 10 short. So basic factories and basic shops can stand almost anywhere, basic offices of 2 floors from 4 on, while skilled work and middle income homes need better places. [game, exported from 0.8 on]
- **`classes` for businesses: `middle` is the basic type, `upper` the skilled one.** Eight plots zoned `middle` for skilled offices stayed empty, with demand for 400 skilled office jobs. [test, code]
- **Low land value costs a factory nothing as long as it has what its type and floors need.** Up to 50 the land counts as fully affordable for basic work. Basic factories need about 4 (2 floors) to 8 (4 floors), skilled ones 29 (2 floors) to 37 (6 floors). At month 892 all basic factories had enough; 16 skilled ones were short, the worst by 9.0, and they leave when more than 10 short. [code, data]
- Six plant props (360, about 150 a month) in the strip behind two skilled factories raised nature from 0 to 50 and land value from 28 to 33 and from 31 to 36, within four months. [data, one case]
- **Read the lot again right before `remove_lot`.** Abandoned plots fill up again when demand returns. Seven factories were removed from a list 150 months old; by then they were in use. [mistake]
- **Low demand empties more offices than low land value.** With demand for basic offices at -70, 10 of 64 stood abandoned for lack of demand and 1 for land value. Check demand per type before zoning, not only unemployment. `check.py` lists what left and why. [data]

- Value comes from the building (30%), clean air (20%), building layout (17.5%), road (15%), safety (15%) and landscaping (12.5%). [code]
- A third, small police station (2x3, 1,220) raised safety from 75 to 83 and land value from 37 to 39 at ten low income lots on the plain 18 m streets, and land value of the whole city from 47.8 to 49.5 in two months. The other two stations had been above 300 residents per worker. Two skilled factories opened at the same time, so not all of it is the police. [test]
- The tallest basic apartments (200 to 400 residents a lot) are the weakest spot of the city: land value 30 to 39 before the station. Keep the floor cap at 4. [test]
- `"classes": ["upper"]` on industry, shops and offices asks for the skilled kind. [code]
- Keep industry away from homes: it pollutes and makes noise, and it wants cheap land. [code] A few small plants barely matter: homes about 90 m away still have air quality 92 to 94 of 100, and the plants themselves 78. [test]
- A taller building needs more land value, and is abandoned if the value stays more than 10 short. [code]
- Quality of life is 40% environment, 40% shops + health + milestones, 20% commute, minus penalties for crime, parking and utility shortages. [code]

- **Greenery near workplaces pays.** Surroundings are a fifth of a business's productivity, and half of that is nature. 160 park pieces near workplaces raised their nature from 52 to 73 and productivity from 79.7 to 81.9, in about 25 months. [code and data, other things were built too]
- **Land value skilled businesses need in practice:** factories 28 and up, offices about 40, shops about 52. New plots at the edge start at 14 to 40 and stay empty. Greenery around factory plots took them from 14 to about 52, and all twelve filled. [data]
- **Homes that move up hold fewer people.** While middle incomes went from 50% to 87%, the city shrank by up to 285 people a month, and basic shops, offices and factories were abandoned for lack of demand (117 at the peak). New homes for low incomes fixed both: 38 plots brought about 6,000 people, abandoned buildings fell to 49, and the balance went from -2,900 to +12,600 a month. Add homes in step with rising incomes. [data]
- **Large blocks move up last.** A home can only move up if there is enough demand for middle incomes for the whole building, so 10-floor blocks wait while small ones take the demand. Keep new blocks at 6 floors. [code, partly a guess]
  - Replacing three 10-floor blocks (940 people) by three plots of at most 6 floors: full within six months, and the first one was middle income within five years. It cost 10,170, nearly all for the removal. [data]
  - All ten blocks were replaced in three steps. Within about ten months after the last step no school was below a socioeconomic context of 40 any more, down from 5. [data, estimated with a simulation of who uses which school]

## Services and utilities

- With power or water over capacity, nothing new is built anywhere. This is the first thing to check when growth stops. [code]
- Free supply: power 2000, water 1000, waste 3500. Use per resident: power 1.33, water 1.25, waste 1.67, so water runs out first, well before 800 residents once businesses are counted. [code] **The free water is used up at about 600 to 700 residents. [test]** At 1.02 or more for a few passes the game empties buildings one by one until the load is back under it. Before zoning, add up the new residents and jobs, and build the pump first when the load would pass 0.8.
- **`residents` in `lots.json` counts users for service lots.** Filter on LC, MC and UC before adding up people, or schools and police are counted as homes. [mistake, month 1007]
- **Check the distance to homes before placing a landfill in a new district.** Two were placed at 57 and 96 m, and the air at the homes around them was 41 and 29 against 89 on average. Keep 175 m or more. [data]
- **Landfills away from homes, no recycling centers.** Both handle 1,000 waste per job. A recycling center costs about 150 a month per job plus 200, a landfill 15 per job plus 25. Building one costs about 3 times as much. It pollutes 15 times less, so it only makes sense beside homes. [code] Two of them pushed the monthly balance from +3,200 to -900; replacing them with landfills brought it to +4,400. [test]
- Parks: every placed prop (tree, bench, statue) counts as nature for homes within about 250 m, bigger props more. Nature makes up half of a home's environment score, which is 40% of quality of life, and also raises health. 60 each, 20 a month times weight and wages. [code]
- Small utilities go a long way: a 3x4 water pump cost 260 and added 2,000 water, a 3x4 gas plant cost 1,060 and added 2,000 power. Together that carries about 1,900 residents with their businesses for water, and about 2,300 for power. [test, extrapolated from the load at 1,290 residents]
- Buildings abandoned for lack of water fill again by themselves, most of them within half a month once there is enough. [test]
- Power runs out next, at about 1,250 to 1,300 residents. Waste load was 0.74 at 1,290, so plan a landfill before about 1,400. [test]
- Size a police station for the whole town: 300 residents per worker. A 2x3 station (6 jobs, built with 2 floors although 1 was asked) cost 1,830 and 880 a month. At 3,588 residents it was at twice its capacity and its productivity was 0, so it added nothing measurable. [test]
- Police prices scale with size: 2x3 cells 1,830 (6 jobs), 4x3 cells 3,660 (12 jobs). A 4x3 station beside the 2x3 one raised security from 68 to 91 and quality of life from 42 to 48 within a month. Residents pick a station by distance and crowding, so the old one recovered too. [test]
- A 5x3 hospital cost 6,075 (12 jobs) and 1,780 a month. At 4,668 residents, health went from 4 to 61 and quality of life from 46 to 58 within a month and a half. [test]
- A 6x5 high school cost 3,750 (18 jobs). Education went from 34 to 50 within three months at 4,970 residents. [test]
- Larger utilities are cheaper to run: a 4x6 gas plant cost 3,620, has 7 jobs and about 1,250 a month, against 2 jobs and about 750 a month for a 3x4 plant. That is about half the cost per unit of power. A 4x6 pump cost 620, has 5 jobs and about 600 a month. [test, running costs from the total per type]
- Removing a service lot refunds its full price. Replace small utilities by a large one and close the small ones: the monthly balance rose by about 1,800. Check first that the load stays under about 0.8. [test]
- Hospitals: the same 5x3 order gave a 2x3 building for 3,030 (6 jobs, 3 places), and was quoted at 10,090 and 12,075 at other spots. Quote several spots. [test]
- Ask for the price first (`quote`) and set `maxCost`: the same school was quoted at 980 and then at 780. [test]
- The same service order can cost very different amounts, because the game picks the building: a 5x3 hospital cost 6,075 (12 jobs) at one spot and 10,075 (20 jobs) at another. Keep a margin. [test]
- A second high school (6x5, 4,150) took education from 46 to 59 in two months at 6,350 residents: the first one had 349 pupils for about 230 places. [test]
- Replacing a utility: build the new one, check that it runs, and only then close the old one. Never put both in one batch when the first can be refused: water load went to 95% that way. [test]
- Check `airQuality` in lots.json before zoning homes. In the block north of the industrial road it was 0 at the factories and 35 to 47 up at the avenue, against 95 to 99 in the north. Use such blocks for work. [test]
- Education is 50% elementary, 30% high school, 20% university. Without a university the score cannot pass 80. [code] A 5x8 university was quoted at 10,100 to 18,200 depending on spot and building. [test] It costs 2,000 a month plus 40 per job, times a wage factor, so about 3,000. [code for the parts, the total is an estimate] Wait until the monthly balance is about 5,000.
- University: one job per building block, 4 students per worker, about 2,000 per block to build. Students are 3% of residents times (education - 50) / 50, so 56 at 11,100 residents and education 58, and more as education rises. A 3x6 building (8,090) had 4 jobs and scored 0; adding a 6x5 one (18,125, 9 jobs) took education from 58.4 to 64 with both open, at about 5,300 a month together. With only the larger one it was 59.5. [test, formula from code] Work out the jobs from the price before buying.
- Removing a lot gives the building cost back: the 8,090 university was refunded in full 8 months later. [test, one case]
- Milestones are checked when the month changes. The second needs 10,000 residents, education 60, health 50 and low debt; the third 50,000 residents, half middle or upper class, residential taxes of 10% at most and quality of life 70. [code]
- Work out capacity against need before ordering any service. An overloaded one costs the same and does nothing. [test]
- Each small pump costs about 300 a month and each small gas plant about 700, against 280 for the school. [test, from the expenses per type] Most of that looks like a fixed amount per lot, so one larger plant should be cheaper than two small ones. [guess]
- Put a gas plant away from homes: air quality in the first block fell from 95 to 98 to an average of 90 after a small plant and a fifth industry lot were added next to it. [test, both together]
- Service distance costs nothing within 400 m. Beyond that, residents weigh distance against crowding. Place schools and hospitals within 400 m of the homes they serve. [code]
- Quality holds up to 100% use and falls to zero at 200%. [code]
- Places needed per resident: elementary school 0.09, high school up to 0.06 as education rises, police 1. One hospital place serves 500 low income residents, about 330 middle and 250 high. [code]
- Staff cost money whether the building is used or not. Build for now and expand later. [guide]
- Without a hospital, few households move up to middle income. [guide]

## Money

- The game lends money automatically when the balance runs out, up to 100,000 or more. The bridge refuses lots and roads that cost more than the balance, unless the command says `allowLoan`. [code] A road of 4,752 was refused with 4,299 in the bank. [test]
- Lots cost 5 per cell: home 3x8 = 120, industry 6x8 = 240. A small 4x4 school cost 970. [test]
- Removing a home lot cost 240. Think before zoning. [test]
- **Rule from the player: when money is plenty, add to the sovereign fund.** Plenty means: monthly balance above +2,000 and more than 60,000 in cash after paying for the next planned buildings. Deposit what is above 60,000, in steps of 10,000, with `move_fund`. Deposits work: 5,000 moved from cash to fund exactly. [test]
- The sovereign fund ("reserves" in the code) is a savings account. Money in it earns the inflation rate, at most 2% a year. It also lowers inflation by up to 1 point, fully once the fund minus the debt equals six months of tax revenue. Inflation costs the city its rate on cash plus fund. Deposits and withdrawals have no fee or delay. [code] With 50,000 in it at 19,000 tax revenue, inflation went from 2.0% to 1.57%, as calculated. [test] That is worth about 90 a month. Keep enough cash: the game can take a loan when the balance goes negative, even with money in the fund. [code]
- The share of middle incomes follows wealth: 0% at a wealth score of 40, 50% at 55, 100% at 70. Wealth rises with productivity at work, lower taxes, health and home value. Cutting resident taxes from about 19% to 10% should add about 6 points. [code, the effect is an estimate]
- Taxes are set per group (`set_tax`); every group starts at 18%. The budget window has the same setting. [code] Middle class at 16%: residents of that group rose from 1,438 to 1,520 in two months, at a cost of about 230 a month. The group was already growing before, so the cut's own share is not known. [test]
- Debt costs 0.5% interest per month and raises inflation. The game also repays 1% of it a month by itself. A new city starts with a loan of 10,000: repay it in the budget window once there is money to spare. [code]
- All taxes start at 18%. Business investment falls slowly and evenly with tax (0.95 at 10%, 0.90 at 18%, 0.89 at 20%). [code]
- **The low-income tax cut from 15% to 10% moved the middle-income share from 42.2% (month 859) to 53.2% (month 877)**, about twice the 6 points the formula suggested. The monthly balance fell from +12,607 to about -3,350 within six months. After new homes, shops and factories it was +8,846 in month 880, before more services were bought. Residents fell from 65,900 to 63,500 meanwhile, probably because middle-income households take more room, so have new homes ready. [data, one case]
- **The sovereign fund earns nothing in effect:** its interest is as high as the inflation the city pays on it. It does keep inflation at 1% instead of 2% while it is above six months of tax revenue. [code]
- Lower home taxes towards 10% in small steps once the monthly balance is positive, to help households move up. Cut spending first. [guide, quoting the developer]
- `set_tax` changes the tax of one estate type at once. [data]

- **Income of homes (wealth), roughly:** 0.42 x productivity at work, plus 0.7 x productivity x (tax score - 60) / 100, plus 0.3 x rent score, minus penalties for bad health and long commutes. Tax score = 100 x (1 - (0.6 x homes tax + 0.4 x tax of the employer) / 45). The share of homes that can be middle income is (wealth - 40) / 30; high incomes start above 70. [code]
- **Lower the homes tax before the business tax.** One point of homes tax gives about 0.75 wealth, one point of all business taxes about 0.6, and at 112,000 residents a business point costs more (about 19,000 a month against 9,000; an earlier estimate of 12,400 was too low). [code, estimate]
- **Tax swap that worked:** homes from 10 to 7%, businesses two points up, later homes to 6%. Middle incomes went from 53% to 60% of the city in twelve months. The balance fell from +1,600 to -2,200 and was at +3,400 at the end, also because an expensive bus line was removed. Unemployment rose to 3.2% on the way and more basic shops, offices and factories were abandoned. [data]
  - Going on to 2% for all homes worked as well: each point costs about 9,000 a month at first. Wait until the balance is at least that high above zero or growing, take one point, and add homes. At 2% high incomes grew from 228 to 401 in eleven months. [data]
  - One point off all business taxes (20% to 19%) cost about 19,000 a month at 109,000 residents, twice as much as a point off the home taxes, and emptied the bank from 123,000 to 37,000 in about seven months. High incomes grew from 453 to 604 in about fifteen months, partly before the cut. Reversed. Lower one business type at a time. [data]
- **Socioeconomic context of a school** = (75 x middle + 100 x high incomes) / all residents of the homes that use it. For 40, about 53% of them must be middle income. Incomes change slowly, so mix new districts instead of filling them with low-income homes only. [code]

## Guide tips the code does not support

- "Above 20% business tax, investors stay away": the investment formula has no jump at 20%. The 20% mark only appears in the tutorial's advice. Lower is still better.

## Open questions, next experiments

Change one thing at a time, and use the same number of homes in each variant.

1. (Answered in round 1: 96 m fits two rows exactly.)
2. Industry distance: air quality and land value of homes at 100, 200 and 400 m.
3. Road type: does an 18 m tree-lined street earn back its upkeep compared with a plain 12 m street?
4. Jobs balance: does 1 job per 2 residents keep unemployment between 0 and 5%?
5. Grid or main road with side streets: which keeps `flowMean` higher at the same population?
6. Taxes: 18% against 10% for homes, watching households moving up and cash flow.

## Experiment log

Newest first. One entry: date, game month, what was built, what was expected, what happened, which rule changed.

- **2026-12-22, round 15, months 138 to 142, homes and work in step.** Extended the work street with 3 factories and linked it to the avenue, built a far north street (z -510) with 8 houses, 3 apartment lots, 2 offices and 2 shops, for 6,447. Result: residents 7,541 to 8,118, jobs 3,312 to 3,600, monthly balance +2,257 to +3,608, quality of life 70. Unemployment peaked at 8.2% for about two months and ended at 2.6%. Education fell from 60 to 58.5 because of the newcomers. Power is at 80%.

- **2026-12-22, round 14, months 133 to 137, safety and land value.** Built a small police station, 2 skilled factories, 110 m of tree-lined road, 6 houses and 2 apartment lots, for 3,766. Result: land value 47.8 to 50.3, safety 91 to 94, quality of life 68 to 69, residents 7,226 to 7,545, unemployment 3.8%, monthly balance +2,315 to +2,237. Wealth did not move (45.8 to 45.8): most newcomers have a low income.

- **2026-12-22, round 13, months 125 to 132, utilities, a northern neighbourhood and a work street.** Built a large gas plant and a large pump and closed two small plants and a small pump. Then a tree-lined street at z -630 with 6 houses, 4 apartment lots, 3 shops and a school, and a work street at z -1060 with 3 industry lots, plus 2 shops and a small factory for skilled staff elsewhere. Net cost 9,303. Result: residents 6,611 to 7,188, jobs 2,854 to 3,134, monthly balance +1,656 to +2,313, quality of life 68, unemployment 3.6% after a peak of 9.1% while the homes filled before the jobs came. Mistake: closed the old pump before the new one was bought. One skilled shop is still empty.

- **2026-12-22, round 12, months 119 to 125, a tax cut and more homes.** First round with mod version 0.2. Middle-class tax from 18% to 16%, then 6 houses, 3 apartment lots and 90 m of road for 2,294. The player put 50,000 in the sovereign fund. Result: residents 6,250 to 6,623, middle income residents 1,438 to 1,703, jobs 2,782 to 2,854 without zoning any work (two empty offices filled), unemployment 1.5% to 4.5%, monthly balance +1,411 to +1,659, quality of life 68. Power and water are at 79%, so utilities come first in the next round.

- **2026-12-22, round 11, months 105 to 116, a northern avenue and a second high school.** Built 6 apartment lots, 6 houses, 3 offices, an industry lot, 3 roads (a tree-lined avenue at z -750, x 1010 to 1310) and a high school, for 9,979. Result: residents 5,724 to 6,320, middle income residents 1,248, education 47 to 59, quality of life 65 to 67, unemployment 2.3%, monthly balance +561 to +1,041. The goal of +2,000 a month was not reached, because the high school was needed more. Two offices are still empty.

- **2026-12-22, round 10, months 95 to 104, a second hospital and cheaper utilities.** Built a 4x6 gas plant, a 4x6 pump, 4 apartment lots, 4 industry lots, a shop, 90 m of road and a second hospital, and closed two small gas plants and a small pump. Net cost 14,251. Result: health 52 to 79, quality of life 59 to 65 (best so far), residents 5,430 to 5,724, unemployment 1.6%, monthly balance +1,682 to +561. Mistake: the utilities were oversized (load 0.5) and the hospital cost 4,000 more than estimated. Unemployment of 1.5% is too low: demand for business fell below zero and residents left slowly.

- **2026-12-22, round 9, months 88 to 94, a central avenue (z -975, x 790 to 1330).** Built a tree-lined 18 m avenue, a link road, 6 houses, 3 apartment lots (2 to 4 floors), 2 shops, an office and a second landfill, for 7,379. Result: residents 4,970 to 5,430, unemployment 3.0%, traffic 87 to 93, quality of life 59, monthly balance +1,170 to +1,689. Health fell from 60 to 52: the hospital has 6 places and 11 patients. The player repaid the starting loan (4,213 left).

- **2026-12-22, round 8, months 82 to 88, high school, power and capped homes.** Built a high school, a gas plant and 4 apartment lots (6x8, 2 to 4 floors), for 5,770. The game has no low density park, so that test was dropped. Result: residents 4,597 to 4,993, unemployment 1.9% to 3.4%, education 34 to 50, quality of life 60. The start of the industrial road is slow again (flow 0.6), traffic score 85. Monthly balance +1,926 to +1,162, because of the running costs of the school and the plant.

- **2026-12-22, round 7, months 77 to 81, second route to the industry, jobs, third school, fourth pump.** Built 3 roads, 5 industry lots, 2 shops, an office, a school and a pump, for 6,738. Result: unemployment 9.2% to 1.8%, traffic 89 to 97, education 29 to 33, quality of life 58 to 59, monthly balance +1,185 to +1,930. Residents 4,660 to 4,606, because most homes are full and a few households left. Demand for shops, offices and industry is now below zero and one lot stays empty: 336 jobs at once was slightly more than the town could staff. Homes are next.

- **2026-12-22, round 6, months 60 to 75, safety and health.** Built a third pump, a 4x3 police station, a 5x3 hospital, a third gas plant, 2 shops, 4 industry lots and 75 m of road, for 12,625. Goal: quality of life 50 or more. Result: quality of life 42 to 58, health 4 to 61, security 68 to 90. The services cost money: monthly balance +2,543 to +1,146. Residents 3,588 to 4,660 because the apartments kept growing. Unemployment 7.7% to 9.2%, education 33 to 29 and traffic 96 to 82, with the industrial road as the bottleneck.

- **2026-12-22, round 5, months 48 to 58, catching up without zoning homes.** Built 7 industry lots, 2 shops, 2 offices, a second school, a small police station and 75 m of road, for 5,300. Expected: unemployment below 5%, quality of life about 55. Result: jobs 898 to 1,440, unemployment 11.3% to 7.7% (4.1% at its lowest), education 20 to 33, monthly balance +938 to +2,551. Quality of life fell further, 45 to 42, and security went from 69 to 68. Two causes: the apartments grew by themselves to 3,588 residents, and the police station was far too small. Water load is 0.91 and power 0.83.

- **2026-12-22, round 4, months 36 to 48, a third block with apartments (x 790 to 970, z -870 to -700).** Built 5 roads, a landfill, a second pump, a second gas plant, 11 medium density home lots, 3 industry lots, an office and a shop, for 9,132. Result: from 1,290 to 2,692 residents and from 569 to 898 jobs. Unemployment 3.3% to 11.3%, quality of life 55 to 45, education 35 to 20, security 79 to 69, land value 42 to 35, monthly balance +1,195 to +939 because the new services cost more than the new taxes brought in. Security among the apartments was 39 to 64. Traffic stayed free. Mistake: all homes were zoned at once, with jobs for about a quarter of the newcomers. The player chose to end the round there, so the fix moves to round 5.

- **2026-12-22, round 3, months 17 to 24, same town plus a second block to the north (x 610 to 790, z -1040 to -820).** Built a pump, a primary school, a link road, a block with an 18 m main road, 24 homes, a small gas plant and 1 industry lot, for 8,458. Expected: about 1,200 residents and the empty buildings back in use. Result: 1,290 residents, 569 jobs, all 68 lots in use, monthly balance +1,156, education 0 to 35, quality of life 55. Unplanned: power reached 0.99, so the gas plant was added in time. The shop was skipped because shop demand was negative. New block against old: land value 47 against 42, air 99 against 90, quality of life 56.3 against 55.6. That isn't a clean comparison of road types, because the old block is next to the industry and the gas plant. Middle income demand fell to about zero, and health is still 4.

- **2026-12-22, round 2, months 10 to 14, same town.** Zoned 19 homes, 2 shops and 2 industry lots along the existing streets for 3,270. Expected: about 700 residents, water load about 0.93, pump in round 3. Result: 708 residents within a month, water load 1.11, and seven buildings abandoned (5 homes, 1 shop, 1 industry). It settled at 579 residents, 282 jobs, water load 1.01. Monthly balance from +109 to +900, quality of life 57 to 55. The water estimate only counted residents and left out the new jobs. Rules changed: water, industry distance.

- **2026-12-22, round 1, months 2 to 6, new city, x 580 to 1000, z -1250 to -1040.** Built one block of 12 m streets with a 180 m extension, 12 homes, 1 shop, 2 offices and 2 industry lots, for 5,701. Expected: homes fill, monthly balance turns positive. Result: 261 residents by month 4 and then no growth, because all homes were full. 147 jobs, unemployment 2.9%, monthly balance from -167 to +104, quality of life 57, traffic free. One office and one industry lot stayed empty. Industry 160 m from the nearest homes: their air quality is still 98 to 99 of 100. Rules changed: block depth, zoning after roads, loan guard.

- **2026-12-22, months 1 to 11, test area x -20 to 215, z 270 to 410.** Four roads and 15 small lots (homes, shops, industry, one school). Tested the commands and the costs above. Month 11: 240 residents, 103 jobs, unemployment 2.9%, cash flow +33, water load 0.38, traffic free. Demand: LC 118, MC 101, offices 34, shops -28, industry -6. Too small to say anything about traffic or layout. Next step from this: homes and basic offices, no shops.

## Keeping this file useful

- Before a round: read the rules, and pick at least one [guess], [guide] or [code] rule that the round can test.
- After a round: add a log entry, also when the result was disappointing. Change the tag to [test] only when the city showed it, and give the numbers.
- When a test contradicts a rule, correct the rule and say in the log what it used to be.
- One city and one run is weak evidence. Say so when a rule rests on that.
- Keep it short: merge rules that say the same thing and remove what no longer matters.

## Sources

- The game's own code, v1.2, and our test city.
- https://citystateguides.com/ (about Metropolis; mixes tutorial texts, patch notes and developer replies)
- https://www.wikiskylines.com/en/citystate-metropolis/tips-and-tricks/ (about Metropolis; mostly the tutorial's advice)
