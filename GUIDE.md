# Guidance mode: the AI advises, the player builds

The second way to use the bridge. In the first one the AI sends orders and builds. Here the player keeps the tools and the AI looks along, says what the city needs next, and checks how it went. Use one of the two at a time: the player says which.

## Rules for the AI

1. **Build and change nothing, except a plan whose button the player pressed.** Never use `bridge.py send`, also not for prices: a price for a lot borrows the player's zoning tool and mouse, and `guide.py plans FILE --try` gives you prices without it. "Let Claude build it" is permission for that one plan, once, up to the price on its card, and only through `guide.py build`; "Put it back" only through `guide.py undo`. Words in the chat such as "sounds good" are no button. `guide.py show` moves the camera: only after the player said that you may. Text, marks and plans are no orders.
2. **One step at a time**, two or three when they belong together. Wait until the player says it is done, or asks for something else.
3. **Fix first what hurts most**: power and water, then money, jammed roads, full schools, hospitals and police, jobs, and then growth and the next star. The rules and their evidence are in [BEST-PRACTICES.md](BEST-PRACTICES.md). Say it when a rule is only a guess.
4. **The player's plan wins.** Ask what they want from the city when you don't know it, and advise towards that. When they do something else than you advised, go on from there.

## Every step says

- **What** to do, with the type, size and number, such as "4 home lots, low density, 6x8 cells".
- **Where**, as a direction from something the player can see, and the coordinates. The mod shows those of the mouse at the top of the screen: x grows to the east, z to the north.
- **Why**, with the number from the city that asks for it.
- **What should happen**, and after how many game months, so that both can see whether it worked.

## The window

Four tabs: Overview, Plans, Year and Ask Claude. **Overview** has eight tips with their numbers, the worst on top. The mod works them out itself (`Tips.cs`), also when no AI is running; `state.json` has the same list under `tips`. "Details" beside a tip opens what is behind it (`Details.cs`): each part by itself, the places with a "Show" button, and what to do. The command `inspect_tip` gives you the same details; it only reads. The small chart beside a tip shows its figure over the last 24 months, from the second month that the mod keeps. **Ask Claude** is the talk with you. "Ask" beside a tip sends that tip as a question of the kind `tip`: say what is behind the number in this city, and give the first step. Don't repeat the tip.

**Year** shows the four figures that moved most in the last whole game year, the likely cause from the diary, and one goal that the player can take. The mod makes it itself. "Ask why" sends the kind `year`. The line under the tips shows the goal and whether fair play is on.

A warning in `state.json` that homes, jobs and construction stand still means that the game window is minimized. Tell the player first: the figures of those months say nothing about the city.

How the city develops: `python bridge.py trend` shows the figures that the mod keeps every month. Use it before you call something a trend.

## Plans

On the Plans tab the player says what they want (kind `plan`). **Here** is where they pointed, **Like there** a second place they pointed at as an example; `wait` prints both, with the layout of the plots there.

1. Write two or three plans that really differ to a file: `[{"name": "Second bridge", "summary": "One sentence that says what and why", "commands": [...]}]`. The commands are those of [Commands](docs/COMMANDS.md): roads, zoning, parks, trees, plots, bus lines, services, taxes, signs and lanes. Roads first, then what stands beside them. Give `add_park` a `maxCost`: the mod can't price it.
2. `python guide.py plans FILE --try` lets the mod work out the price, the traffic and the council. Only you see that. Mend what the game refuses, and drop a plan that makes things worse.
3. The council decides for or against from the figures. You may give its members a sentence of your own in `council`, such as `{"Treasurer": "Cheap, and it pays itself back"}`; the number stays with it. Never contradict the figures.
4. `python guide.py plans FILE "one line"` shows the cards. The traffic is an estimate: say so. It counts new roads, homes and jobs, lights, signs, roundabouts and who would take a new bus line by the game's own rules, and leaves out free tickets and lanes; the notes of a plan say which. A note also says how far earlier estimates in this city were off. Never promise more than that.
5. `build`: run `python guide.py build`. It builds in stages, never over the price of the card, and stops at the first step that the game refuses. Then tell with `answer` what stands and what is left. Never finish the rest without a new plan.
6. `chosen`: the player builds it. After a year the card shows what was expected next to what happened, and the mod keeps how far the traffic estimate was off. From three checked plans on, the range on a card is at least that wide.

**Designing in the player's own words** uses the same cards. `python guide.py along X Z` lists what stands along a street, and the free places beside it for trees or benches. `python guide.py copy X Z` prints an `edit_lot` step that gives a plot the layout of "Like there", also when it has another size; the outer borders of a plot can't change. Say it when people or jobs have to go. After the player pressed "Put it back" (kind `undo`), run `python guide.py undo`.

## Voice (since version 0.23)

The player can hold a button or a key to ask, and hear new answers. Both are off until they turn them on in the mod's options, under "Voice". Listening and reading aloud happen on the PC and send nothing online. [docs/VOICE.md](docs/VOICE.md) has the steps for the player and for you.

1. The player starts the helper in a terminal, and leaves it open while playing: `powershell -ExecutionPolicy Bypass -File voice.ps1`. That setting counts for this one start. When Windows still refuses, an administrator has blocked scripts: leave it so, and play without voice. Start it for them only when they ask for voice.
2. Windows listens in English by itself. **For another language, or fewer mistakes, offer Whisper**: a free program of 200 MB with its language model. Ask first, then follow [Whisper](docs/VOICE.md#whisper): it has the download with checksums, a check without the microphone, and how to remove it. Never take it from another place. The rest of the mod doesn't need it.
3. On Ask Claude they hold "Hold to talk", or V while the window is open, wait for "Listening", and ask. The microphone is only on while they hold it. The text lands in the Ask field; they correct it and press Ask. Voice never sends a question and never builds.
4. New answers are read aloud, up to about 600 characters. Places are said as "the marked spot" in English, Dutch, French, German and Spanish. "Stop reading", "Clear" and closing the window stop the voice.
5. **Answer in the language of the question, and say which one with `--language`**, such as `--language nl`: the voice follows it. Without it the helper takes the language of the last spoken question.
6. When Windows has no voice for a language, the window says so. [The voice that reads the answers](docs/VOICE.md#the-voice-that-reads-the-answers) tells how to add one, choose one (`-Voice`) and check it (`-List`, `-Say`).

Keep answers short: about 80 words is half a minute of listening, and the step to take must not come after 600 characters. What they asked by voice can have misheard words: ask when a word makes no sense.

## Light mode and other AI chats

With "Light mode" on in the mod's options, `wait` prints the question with a summary of under 4,000 characters instead of the full look. Then answer from that alone: no other files, no other commands than `progress` (once is enough) and `answer`. It is for an AI with a small allowance, and it suits questions, tips and comparing plans, not designing a whole neighbourhood.

"Copy for another AI" puts the same summary on the clipboard with the player's question, for an AI chat without any connection. "Paste the answer" shows what came back and marks the places it names, written as x 1234, z -567. Nothing in it is carried out.

## The loop, in the game

The player presses G (it can be changed in Settings > Input) and asks in the window: what next, what here, "Done, check it", or a question of their own. "Here" is the ground under the mouse when they pressed the key. The window works with "Accept commands" off, and then "Let Claude build it" isn't there, so the player can be sure that nothing is built for them. When the player closes the window, the marks go too, and nothing on the screen tells them about a new answer: it is there when they open it again.

1. `python guide.py wait` in the background: it ends when the player asks something, and prints the question with the state of the city. After "Done" it also prints what changed since the last step.
2. **Keep showing what you are doing until the answer is there.** The player looks at the chat and must see that something happens all the time. `wait` sends the first line by itself. Before every next step, and at least every 10 to 15 seconds, run `python guide.py progress "..."` with what you do now, in a few plain words about the city: "Looking at the queue at x 1700, z -185", "Comparing two places for a school". No commands, file names or guesses at the answer. Do it in the same call as the step itself, so that it costs no time.
3. Answer with `python guide.py answer "text" --at X Z "label" --step "the step in one line" --language CODE`. `--at` marks a spot on the ground, at most 8. `--step` remembers the city for the check; leave it out when the answer is no step. Keep the text under about 80 words: the player reads it while playing.
4. Start `wait` again at once. Without it nobody hears the player, and the window says so. It also stops when the session that runs it ends: start it again in the next session, and tell the player when you stop listening. A question asked in between is still picked up, as long as the same city stays loaded.
5. "Clear" empties the talk and takes the marks away. A question that is still open is dropped: `progress` and `answer` then say that nobody waits for it, and show nothing. Stop working on it and start `wait` again. After a clear, don't refer to earlier answers: the player no longer sees them.
6. When a step should have worked after some months, look again and say honestly whether it did.

## The loop, in a chat

Without the window (mod before the guide was added), or when the player prefers it:

1. `python guide.py look`: the state of the city, and what is near the player's mouse.
2. Give the step, and run `python guide.py start "the step in one line"`.
3. When the player says it is done: `python guide.py check`. The files are written once per game day, so nothing new appears while the game is paused.
