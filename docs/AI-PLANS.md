# Which AI can you use, and is a free plan enough?

**Short answer:** the tips, charts, details and yearly report in the guide window (key G) need no AI at all. Any AI chat, also a free one in a browser, can give advice through [copy and paste](#with-any-ai-chat-copy-and-paste). For advice from an AI that is connected to the game, a free plan may be enough for some questions. Letting an AI build your city is heavy work, so expect to reach the limit of a free plan quickly.

**We have not tested this mod on a free plan yet.** The plans below come from the makers' own pages, read on 24 December 2026. They change often, so check the links before you choose.

## With any AI chat: copy and paste

Since version 0.20 you can use an AI that has no connection to your game:

1. Press G, open the tab "Ask Claude" and type your question.
2. Press "Copy for another AI". Your question and a summary of the city, under 4,000 characters, are now on the clipboard.
3. Paste it in the AI chat, and copy its answer.
4. Press "Paste the answer". The window shows it and marks the places it names on the ground.

The mod never carries out anything from a pasted answer: you build it yourself. The AI only sees the summary, so it knows less than a connected assistant. The buttons are new, and we have not tried them with a real AI chat yet.

## What a connected AI must be able to do

To read the whole city, make plans or build, the assistant must run on the PC with the game, run commands there and read files there. A normal chat website cannot do that, whether it is free or paid. So for a connected AI the question is not only "is the chat free?", but "does the free plan include the program that works on my PC?".

## The plans

| AI | On the free plan? | What it takes |
|---|---|---|
| Claude | **No.** The free plan does not include Claude Code | Pro is the cheapest plan with Claude Code: $20 a month, or $17 a month when you pay for a year. [Plans](https://claude.com/pricing) |
| ChatGPT | **Partly, and unclear.** Codex is included in the free plan, but the pricing page only names the desktop app there, "subject to rollout". It names the command line from Plus | Plus is $20 a month. No fixed limits are published for the free plan. [Plans](https://learn.chatgpt.com/docs/pricing), [help page](https://help.openai.com/en/articles/11369540-using-codex-with-your-chatgpt-plan) |
| Gemini | **Yes, with a limit.** Google Antigravity, with its command line, has a free plan | The free allowance is renewed each week. Google gives no number, and says that heavier tasks use more. [Plans](https://antigravity.google/docs/plans) |

**About Gemini CLI:** older articles still promise 1,000 free requests a day with a Google account. [Google's own page](https://geminicli.com/docs/resources/quota-and-pricing/) says that Antigravity CLI replaced Gemini CLI for free users on 18 June 2026. The same page still lists 250 requests a day, with Flash models only, for a free Gemini API key. We have not checked whether that still works.

Only Claude Code has been used with this mod so far.

## How much does the mod use?

These are estimates, not measurements:

- **Asking for advice** takes a few requests per question. The assistant reads a summary of the city and answers in a few sentences.
- **Letting it build** takes many more: it reads the city, compares places, asks for prices, sends orders and checks the result, again and again.
- **The guides count too.** [BEST-PRACTICES.md](../BEST-PRACTICES.md) alone is about 95 KB, very roughly 25,000 tokens, each time an assistant reads it in full.

## Getting the most out of a small plan

- Turn on "Light mode" in the mod's options (Mods > Installed > Options). The assistant then gets a summary of under 4,000 characters with each question, and answers from that alone. It suits questions and tips, not designing a whole neighbourhood.
- Look at the Overview in the guide window first. It is free, and often answers "what is wrong?".
- Use [guidance mode](../GUIDE.md) and build yourself, instead of letting the AI build.
- Ask one clear question at a time, about one place or one problem.
- Ask the assistant to use `python guide.py look` and `python bridge.py summary` instead of reading `state.json` and `lots.json` whole. In a large city those files are hundreds of kilobytes each.
- Ask it to read only the parts of BEST-PRACTICES.md that it needs.

Did you try a free plan? An issue on GitHub with what worked helps other players.
