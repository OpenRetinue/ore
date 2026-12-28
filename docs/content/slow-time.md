# The rule ore:slow-time

Slows time for the whole world as long as it lasts. See [a spell that slows time](how-to-abilities.md#a-spell-that-slows-time).

```json
{ "rule": "ore:slow-time", "scale": 0.25, "costs": { "mana": 4 }, "needs": { "mana": 8 } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `scale` | number | required | The share of its speed that time has left, above 0 and up to 1. |
| `costs` | object: [amount](amounts.md) to number | none | What its owner pays for each second of the world. It ends when they cannot pay. Not `life`. |
| `needs` | object: amount to number | what a second costs | How much has to be there for it to begin. |

- Of several, the slowest counts. They are not multiplied.
- Seconds are those of the world. 40 mana at a cost of 4 last 10 of them, which are 40 for the player at a scale of 0.25.
- An amount goes on coming back while it is paid, unless it has a `pause`.
- It is paid in advance for each tenth of a second, all of it or nothing. In a pause of the game nothing is paid.
- With low `needs`, a key that is held flickers between two speeds.
- If its owner is away, it neither counts nor costs anything.
- A status that gives nothing else ends with it.
