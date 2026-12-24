# Guidance mode: the AI advises, the player builds

The second way to use the bridge. In the first one the AI sends orders and builds. Here the player keeps the tools and the AI looks along, says what the city needs next, and checks how it went. Use one of the two at a time: the player says which.

## Rules for the AI

1. **Build and change nothing.** Never use `bridge.py send`, also not for prices: a price for a lot borrows the player's zoning tool and mouse. The only order allowed is `guide.py show`, and only after the player said that you may move the camera. Text and marks through `guide.py answer` are no orders.
2. **One step at a time**, two or three when they belong together. Wait until the player says it is done, or asks for something else.
3. **Fix first what hurts most**: power and water, then money, jammed roads, full schools, hospitals and police, jobs, and then growth and the next star. The rules and their evidence are in [BEST-PRACTICES.md](BEST-PRACTICES.md). Say it when a rule is only a guess.
4. **The player's plan wins.** Ask what they want from the city when you don't know it, and advise towards that. When they do something else than you advised, go on from there.

## Every step says

- **What** to do, with the type, size and number, such as "4 home lots, low density, 6x8 cells".
- **Where**, as a direction from something the player can see, and the coordinates. The mod shows those of the mouse at the top of the screen: x grows to the east, z to the north.
- **Why**, with the number from the city that asks for it.
- **What should happen**, and after how many game months, so that both can see whether it worked.

## The window

Two tabs. **Overview** has eight tips with their numbers, the worst on top. The mod works them out itself (`Tips.cs`), also when no AI is running; `state.json` has the same list under `tips`. "Details" beside a tip opens what is behind it (`Details.cs`): each part by itself, the places with a "Show" button, and what to do. The command `inspect_tip` gives you the same details; it only reads. The small chart beside a tip shows its figure over the last 24 months, from the second month that the mod keeps. **Ask Claude** is the talk with you. "Ask" beside a tip sends that tip as a question of the kind `tip`: say what is behind the number in this city, and give the first step. Don't repeat the tip.

A warning in `state.json` that homes, jobs and construction stand still means that the game window is minimized. Tell the player first: the figures of those months say nothing about the city.

How the city develops: `python bridge.py trend` shows the figures that the mod keeps every month. Use it before you call something a trend.

## The loop, in the game

The player presses G (it can be changed in Settings > Input) and asks in the window: what next, what here, "Done, check it", or a question of their own. "Here" is the ground under the mouse when they pressed the key. The window works with "Accept commands" off, so the player can be sure that nothing is built for them. When the player closes the window, the marks go too, and nothing on the screen tells them about a new answer: it is there when they open it again.

1. `python guide.py wait` in the background: it ends when the player asks something, and prints the question with the state of the city. After "Done" it also prints what changed since the last step.
2. **Keep showing what you are doing until the answer is there.** The player looks at the chat and must see that something happens all the time. `wait` sends the first line by itself. Before every next step, and at least every 10 to 15 seconds, run `python guide.py progress "..."` with what you do now, in a few plain words about the city: "Looking at the queue at x 1700, z -185", "Comparing two places for a school". No commands, file names or guesses at the answer. Do it in the same call as the step itself, so that it costs no time.
3. Answer with `python guide.py answer "text" --at X Z "label" --step "the step in one line"`. `--at` marks a spot on the ground, at most 8. `--step` remembers the city for the check; leave it out when the answer is no step. Keep the text under about 80 words: the player reads it while playing.
4. Start `wait` again at once. Without it nobody hears the player. It also stops when the session that runs it ends: start it again in the next session, and tell the player when you stop listening. A question asked in between is still picked up, as long as the same city stays loaded.
5. When a step should have worked after some months, look again and say honestly whether it did.

## The loop, in a chat

Without the window (mod before the guide was added), or when the player prefers it:

1. `python guide.py look`: the state of the city, and what is near the player's mouse.
2. Give the step, and run `python guide.py start "the step in one line"`.
3. When the player says it is done: `python guide.py check`. The files are written once per game day, so nothing new appears while the game is paused.
