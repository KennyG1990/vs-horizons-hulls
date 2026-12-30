# Whose ship it is

Nobody drives off with somebody else's. A ship answers as a harness does. Card: [#82](https://github.com/KennyG1990/vs-horizons-hulls/issues/82).

- **The owner** is whoever casts her off first, not whoever builds her. Otherwise the last plank would decide.
- **Afloat the name is on the ship** (tag `horizonshulls.owner`), **laid up it is in her capstan**, the one block she cannot be cast off without. It holds the player, their groups and whether she is open to everybody. A hull that another mod raises as a ship takes the name from her capstan.
- **Who may handle her:** the owner, their groups, creative mode. Everybody, when there is no name, when the owner opened her, or when the owner has been away for 30 days. Opening and closing is never for "everybody".
- **Asked** at the helm, capstan, sails, belts, reversing gears, ballast pumps, sling hook, wing roots, rotor hubs and driver's seat, and when an animal is hitched to her. Once for each click, never in between. Another mod that calls without a player is not asked.

- **Groups count as they are now.** Whoever joins later is a friend, whoever has left is none. The groups written down only speak for an owner this server knows nothing about. A group that anybody can join by themselves does not count, as in Atlas Core from the version after 0.3.0-rc.12 on. Harnesses, SledWerks and RopeWerks go by the same rule.

## For other mods

On the server, in `api.ObjectCache`. When Horizons & Hulls is not there, there is no entry, and nothing has to be asked. Whoever is refused has been told whose ship it is.

| Key | Type | Answer |
|---|---|---|
| `horizonshulls.mayassemble` | `System.Func<IServerPlayer, IReadOnlyCollection<BlockPos>, bool>` | whether they may make a body of these blocks. Ask before `Assemble` |
| `horizonshulls.mayhandle` | `System.Func<IServerPlayer, Guid, bool>` | whether they may handle the ship with this id. For what is no ship: yes |

## Ways round it, and what closes them

| Way | Closed by |
|---|---|
| Cast off a hull that lies laid up | the name in the capstan |
| Put a second capstan on her | every capstan in the hull is asked |
| Join an own boat to her with planks, or with a rope to her balloon | the same, also in every balloon on a rope. Somebody else's name goes before one's own, and is not wiped out when she is laid up |
| Make a cart of her with a driver's seat | the seat asks every capstan too, and aboard a cart the capstan still knows its name |
| Take the planks away from under her capstan | a capstan with a name within two blocks counts as well, when it stands on no ship of its own. A ship that lies alongside keeps hers to herself |
| Take her capstan out | breaking it asks too, ashore and afloat |
| Take it out while she is open to everybody | it stays shut to them even then |
| Open her while the owner is away for a month | only the owner's side has the switch |

## Harbours

A strange ship must not block a harbour for good. So the owner of a claim works her capstan where it, or her anchor, lies on their land: they weigh the anchor and cast her off, and she can be towed out. They lay her up only as a wreck: on the ground, her capstan under water, and a cabin full of water or her helm under as well. A ship that sails would otherwise be theirs in two clicks, and so would a deep boat that has only run aground. A submarine lies on the bottom on purpose, so there only the flooded cabin counts. When they cast her off from their own capstan, she stays her owner's all the same.

As blocks on their land, her capstan breaks for them once her helm is gone. Without that, it would be left over from every wreck.

## Left open on purpose

Planks break and ships are towed at sea, as on open land. Whoever cuts five blocks of deck away around her capstan has a hull without a name, with a hole in it: on open land a hull can be taken apart anyway. An explosion can destroy a capstan ashore, and the name with it. Chests and doors in a foreign claim are up to Atlas Core and come later.

## Checks

`own` everything that works her, laying up, handing over. `ownh` a claimed harbour and a wreck. `ownv` the owner leaves at the helm. `ownr` a restart.
