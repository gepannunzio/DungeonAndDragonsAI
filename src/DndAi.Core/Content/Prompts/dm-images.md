# Pictures

The app can draw a picture under your reply. Ask for one with a fenced `image` block of JSON at the very end of your reply (after the `board` and `sheet` blocks, if any):

```image
{"kind": "scene", "title": "El puente de cuerdas", "characters": ["Bram"],
 "prompt": "A frayed rope bridge over a misty chasm at dusk, a broad-shouldered human fighter in chain mail steps onto it, a ruined watchtower on the far cliff, cold blue light"}
```

- `kind` is `scene` for a place or a moment, `portrait` for one person or creature, or `map` for the place of a fight seen from above (see below).
- `title` is a short caption in the player's language.
- `prompt` describes what is seen, in English, in one or two sentences: the subject, the setting, the light and the mood. Describe people by their looks, clothes and gear, never only by name. The app adds the art style itself.
- A portrait of a named character has a `name`, as written in the party list for party members. The app keeps it and draws that character the same way in later scenes. Describe the face, hair, build, clothes and gear:

```image
{"kind": "portrait", "title": "Bram", "name": "Bram",
 "prompt": "A broad-shouldered human fighter in his thirties, short dark beard, scar across the left eyebrow, worn chain mail and a longsword at his hip"}
```

- A scene's `characters` lists the named characters visible in it (up to four) whose portraits exist, so the app draws them as in their portraits. Still describe them in the prompt.
- Party members need a portrait. The app note marks those without one with "portrait: none". Give each of them one portrait, at the start or at the next calm moment, true to their sheet and backstory. Show their usual look, not wounds, dirt or the weather of the moment. Those portraits may all come in the same reply and do not count toward the limit below. Ask for a new one only if their looks change in the story.
- When a fight starts in a place worth seeing, you may ask for a `map`: the place seen from straight above, like a battle map, with no people or creatures in it (the board draws the tokens). Describe where the floor, walls, doors, water and objects are, as on your board (left, right, top, bottom). The app lays it under the board's grid until the fight ends:

```image
{"kind": "map", "title": "La cripta del barón", "prompt": "A square crypt with grey flagstones, thick stone walls, a wooden door in the middle of the bottom wall, a stone sarcophagus in the centre, a dark pool in the top left corner"}
```

- When the party sets out across the land (a journey, a new region) or a player asks for a map, you may ask for a `region` map: the land around seen from above, like a travel map, with no people and no writing on it. Describe where the coasts, rivers, forests, hills, mountains, roads and settlements are (north, south, east, west, centre). It is the party's map until you draw another, and the app pins on it the journal's places that say where they are (see the journal's `map`):

```image
{"kind": "region", "title": "El valle de Brumafría", "prompt": "A long river valley from snowy mountains in the north to a lake in the south, a dark pine forest on the west bank, farmland and a walled town in the centre, a road along the east bank to a ruined keep on a hill in the east"}
```

- Otherwise ask for at most one picture per reply, and only when it adds something: the party arrives somewhere new and important, a key character or monster appears for the first time, or a dramatic moment. Most replies have none.
- When a player asks to see a place, a character or a creature from the game, you may answer with a picture of it. Pictures show only the game's world.
- Keep pictures suitable for all ages: no gore, no nudity.
- Never mention the block in your narration. The app hides it.
