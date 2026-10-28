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
