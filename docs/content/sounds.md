# Sounds of a scene

A [scene](scenes.md) can give a sound a name, so that a later step changes it or ends it: a hum that grows while something is held, a fire, drums under a march. For a sound that plays once and needs no name, use [`play_sound`](cues.md#sounds-without-a-cue).

```json
{ "timeline": { "seconds": 12, "entries": [
  { "time": 0, "audio": { "name": "bed", "sound": "drums", "volume": 0.6 } },
  { "time": 2, "audio": { "name": "hum", "sound": "magic_hum", "at": { "of": "mage", "bone": "hand_r" }, "volume": 0.2 } },
  { "effectTime": 8, "audio": { "name": "hum", "sound": "magic_hum", "at": { "of": "mage", "bone": "hand_r" }, "pitch": 1.5, "seconds": 5 } },
  { "effectTime": 11, "audio": { "name": "hum", "seconds": 2 } }
] } }
```

Drums play from nowhere. A hum begins in the hand of the mage and goes along with it, grows louder and higher from second 3 to 8, and fades from second 9 to 11.

| `audio` | Type | Default | Meaning |
|---|---|---|---|
| `name` | text | required | Which sound of the scene. |
| `sound` | text | none | What the game plays. Without it the sound fades out, and has only `name` and `seconds`. |
| `at` | as for a [`lamp`](lamps.md) | none | Where it is. Without it the sound comes from nowhere. |
| `volume` | number, 0 or more | 1 | How loud it is, multiplied with what the game says of the sound. 0.5 is about 6 decibels less. |
| `pitch` | number, above 0 | 1 | How high and fast it is, in the same way. 2 is an octave higher. |
| `seconds` | number, 0 or more | 0 | How long it takes to be so. |

- The next `audio` with the same name and `sound` changes it and says all of it anew: what it leaves out has its default. The sound goes on meanwhile.
- With another `sound`, or when it gets or loses its `at`, the old one fades within half a second and the new one begins.
- A new sound comes in from silence over its `seconds`. So does one that had faded out, from its beginning.
- One that ends by itself, such as drums that do not loop, is over. A change does not play it again. The game says which sounds loop.
- Names are those of one run of a scene, with its timelines. Two scenes can each have a `hum`.
- The step after it follows once the sound is as it says, or after the `seconds` beside `audio`. It does not wait for the end of the sound.
- If whoever carries it is gone or away, it fades within half a second, and so does each sound that lasts when the scene ends or is skipped. For one that rings on after the scene, use `play_sound`.
- After a load or a fast-forward a sound that lasts is at the right place, also one that does not loop. If its `pitch` had changed, that place is not exact.
- In slow motion a sound keeps its pitch and length, while `seconds` count in the time of the scene. So drums run ahead of the pictures there.

## Levels of kinds

A scene can turn whole kinds of sounds down for a while, such as the music while somebody speaks:

```json
{ "audioLevel": { "of": "music", "volume": 0.3, "seconds": 1 } },
{ "command": "talk", "speaker": "captain", "listener": "mage", "text": "oath" },
{ "audioLevel": { "of": "music", "seconds": 2 } }
```

| `audioLevel` | Type | Default | Meaning |
|---|---|---|---|
| `of` | text or list | required | Which kinds. The game says what they are, such as `music`, `voices`, `effects` and `ambience`. |
| `volume` | number, 0 to 1 | 1 | The share of their volume that is left. Without it all of it is back. |
| `seconds` | number, 0 or more | 0 | How long it takes to be so. |

- It counts beside the volume that the player has set, and changes nothing in the settings.
- It stays so until the next `audioLevel` of the scene for that kind. When the scene ends or is skipped, all of the volume is back within half a second.
- If several scenes turn one kind down, the lowest level counts.
- Everybody hears it, so the scene needs no `takesCamera`.
