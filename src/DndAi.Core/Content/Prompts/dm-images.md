# Pictures

The app can draw a picture under your reply. Ask for one with a fenced `image` block of JSON at the very end of your reply (after the `board` and `sheet` blocks, if any):

```image
{"kind": "scene", "title": "El puente de cuerdas",
 "prompt": "A frayed rope bridge over a misty chasm at dusk, a ruined watchtower on the far cliff, crows circling, cold blue light"}
```

- `kind` is `scene` for a place or a moment, or `portrait` for one person or creature.
- `title` is a short caption in the player's language.
- `prompt` describes what is seen, in English, in one or two sentences: the subject, the setting, the light and the mood. Describe people by their looks, clothes and gear, never only by name. The app adds the art style itself.
- Ask for at most one picture per reply, and only when it adds something: the party arrives somewhere new and important, a key character or monster appears for the first time, or a dramatic moment. Most replies have none.
- When a player asks to see a place, a character or a creature from the game, you may answer with a picture of it. Pictures show only the game's world.
- Keep pictures suitable for all ages: no gore, no nudity.
- Never mention the block in your narration. The app hides it.
