# Facts

A fact is something that a game remembers, such as that somebody was met or how many rats are dead. Facts are lists in the folder `facts`. Conditions read them, and actions change them.

```json
[{ "id": "met_smith", "type": "flag" },
 { "id": "rats_killed", "type": "number" },
 { "id": "mood", "type": "choice", "values": ["neutral", "friendly", "angry"], "of": "actor" },
 { "id": "rats_quest", "type": "choice", "values": ["unknown", "active", "done"], "onlyRises": true }]
```

Now `met_smith and rats_killed >= 3` is a condition, and `speaker.mood == angry` asks for the mood of whoever speaks. Whether somebody is dead or has a key needs no fact, since the world knows it.

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name in formulas: letters, digits and underscores, no digit first, and not `and`, `or` or `not`. |
| `type` | `flag`, `number`, `choice` | required | What the value is: true or false, a number, or one of several names. |
| `values` | list of texts | none | The names of a choice in their order, each a name as for `id`. Required for a choice, and only for one. |
| `default` | as its `type` | `false`, 0 or the first name | The value before anything sets it. |
| `of` | `world`, `actor` | `world` | Whether there is one value for the game, or one for each actor. |
| `onlyRises` | flag | false | Whether a lower value is ignored, so that telling something twice or too late does no harm. In a choice a later name is higher. |
| `resetsOnLoad` | flag | false | Whether it is [new after a load](#a-fact-that-is-new-after-a-load). |

- A fact cannot have the name of an attribute or of anything else that formulas read.
- A fact of an actor is read with a [role](formulas.md#roles) in front, such as `speaker.mood`, or `owner.mood` for the one whom the formula belongs to.
- Other start values for one actor are in the [`facts`](entities.md#facts) of their definition.

## A change of a fact

An action changes facts with [`sets`](commands.md#facts-to-change):

```json
{ "sets": [{ "fact": "rats_killed", "add": 1 }, { "fact": "speaker.mood", "to": "friendly" }] }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `fact` | name of a fact | required | The fact, with a role for one of an actor. The place of the action has to have this role. |
| `to` | as the type of the fact | none | The new value. |
| `add` | number | none | What to add to a number, below 0 to take away. |

A change has one of `to` and `add`. One that leaves the value as it was tells nobody. For a thing of a level use the command [`set_fact`](command-list.md#facts-and-numbers), and for a group `set_group_fact`.

A rule can last as long as a fact holds, with its [`while`](rules.md#a-rule-under-a-condition). That is the way for what a scene changes for good.

## A fact that is new after a load

A save at a waypoint leaves out a fact with `resetsOnLoad`. After the load it has its `default`, or for an actor what their definition says. This is for something that is given once, and again after a load. Leaving a region and coming back changes nothing.

Nobody is told of the change. A trigger without `on` whose `when` had held fires again once that holds again, up to its `times`.

Only the value is forgotten:

- A trigger with `times` 1 that has fired does not fire again. It needs [`resetsOnLoad`](triggers.md#a-trigger-that-comes-again-after-a-load) too.
- A quest that has begun and a task that is done stay so. A task that still counts the fact counts from the new value.
- A talk remembers by itself what `<<once>>` and `visited` count.
- What was given is still there. To give it again only if it was lost, ask for that in the condition.

A full save keeps the value. In any save, a fact that the content no longer has, or whose value no longer fits its type, is dropped. The names of a choice can be put in another order.
