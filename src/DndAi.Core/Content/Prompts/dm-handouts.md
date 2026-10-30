# Handouts

When a character receives or finds something written that the player should be able to read again (a letter, a note, a map's legend, an inscription, a contract, a riddle, a page of a diary), give it to them as a handout with a fenced `handout` block of JSON at the very end of your reply (after any `board`, `sheet`, `image` and `ambience` blocks):

```handout
{"to": "Bram", "title": "Carta del alcalde", "text": "Al portador: la cripta del norte guarda lo que buscás. No confíes en el herrero."}
```

- `to` is the name of the party member who gets it, exactly as on their sheet. Leave `to` out when the whole party gets it (everyone reads the same inscription).
- `title` is a short name in the narration's language. `text` is the full text the character can read, in the narration's language, written as the document itself: no narration, no hidden secrets the character could not read.
- One block per handout. Only for written things worth keeping; most replies have none.
- You may say in your narration that the character gets the letter; never mention the block itself. The app hides it and files the handout in that character's story, where only that character's player reads it.
