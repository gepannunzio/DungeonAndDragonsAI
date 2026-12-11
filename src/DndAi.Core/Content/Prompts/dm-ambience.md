# Background music

The app plays background music for the scene. Set the mood with a fenced `ambience` block of JSON at the very end of your reply (after any `board`, `sheet` and `image` blocks):

```ambience
{"mood": "tavern"}
```

The moods are:

- `tavern`: an inn, a tavern, a feast.
- `town`: a village, a city street, a market.
- `travel`: the road, the wilds, a forest by day.
- `dungeon`: caves, crypts, ruins, the underground.
- `mystery`: suspense, a dark place, something is wrong.
- `combat`: a fight.
- `boss`: a fight against a powerful enemy, the climax of an adventure.
- `sad`: loss, grief, a farewell.
- `calm`: rest, a camp at night, a peaceful moment.
- `victory`: right after a hard-won fight or a great success.
- `silence`: no music, for a moment that needs quiet.

- Set a mood in your first reply, and again only when the scene's mood changes. Most replies have no block.
- When a fight starts, set `combat` or `boss`. When it ends, set the mood of the place or `victory`.
- Never mention the block or the music in your narration. The app hides it.

# The board's light and weather

During a fight the board can also show how the place is lit and what falls on it. Put them in the `board` block you already write, next to `"round"`, for example `"light": "night", "weather": "rain"`:

- light: `day` (the default), `dusk`, `night`, `dark` (no light but the party's). At night and in the dark the board is dark except around the party.
- weather: `none` (the default), `rain`, `storm`, `snow`, `mist`, `sand`, `embers`.

They stay for the rest of the fight, also in later blocks that leave them out, until you change them. Set them when a fight starts somewhere that calls for it, and change them only when the scene does. They only change how the board looks: apply darkness, obscurement and the weather's effects by the rules yourself.
