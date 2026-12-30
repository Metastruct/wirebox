# Wiremod for S&box

## Meta Construct addon

Open `wirebox.sbproj` in the s&box editor. This checkout uses scripts under
`Assets/wirebox` and the parent game's toolgun and signal system. The SandboxPlus
installation instructions below describe the original fork only.

### Placing devices

Pick a thumbnail in the tool settings or enter a mounted `.vmdl` path with
physics. The first tile is the tool's default. An unavailable model falls back
to that default. Aim at the mounting surface and press **Reload** to rotate in
90° steps. Primary fire welds to the surface, including the world. Secondary
fire places a loose prop. Hold **Snap** to use the toolgun grid.

### Wiring

- **Wire Camera:** the lens faces away from its mounting surface. Place a
  **Wire Camera Screen**, then select its **Camera** input and the camera's
  **Self** output with Wiring. Alternatively, link their Camera ports in the
  context menu. An unlinked screen reads **NO SIGNAL**. The screen updates
  within 1,024 units; use the FPS and FOV inputs to adjust the feed.
- **Context menu:** connect a Wire Button's **Pressed** output to **A** and **B**
  on an Add gate. Connect **Out** to a Digital Screen's **Value**. Pressing the
  button should display `2`, and releasing it should display `0`.
- **Wiring tool:** select the destination input first, then the source output.
  Scroll or right-click to cycle ports. Reload cancels a selection or disconnects
  the highlighted input. Use this tool for the full gate port list, vectors,
  entity references and text. Avoid driving an input from both systems.
- **Tool Menu** (default middle mouse) switches from Wiring to Wire Gates.
  Hold **Run** while pressing it for Wire Debugger. Press Tool Menu in either
  tool to return to Wiring.
- **Wire Gates:** primary fire on an existing gate changes its type, keeping
  matching Wirebox inputs. Hold Run to place a new gate instead. Use a Constant
  to increment its value, or hold Run while using it to decrement.

Native signals also expose Ranger distance, Speedometer speed, Weight Scale
weight, Forcer controls, device lengths, Weight, Camera and Camera Screen.
Gate A and B appear only when present. Gate Out sends numbers, booleans as
0 or 1, and vector lengths. Native signals are sampled on physics ticks.

### Local regression check

In a solo play session, run `Tests/WireSmoke.cs` as a method body through the
editor's `run_csharp` tool (`path` takes an absolute filename). It exercises
every gate, checks reconnection and defaults, and sends native signals from a
button through an Add gate to a Forcer. Expect `Failures: []`. The test removes
its temporary objects. Restart play after script edits if Breen reports stale
callbacks.

## Original SandboxPlus fork (historical)

Broken while we migrate from 2023's Entity system to the new Scene system, and adapt to the removal of what little official addon support existed before.

For the old version using the Entity system, see [2023-entity-system](https://github.com/wiremod/wirebox/tree/2023-entity-system) branch.


Early WIP (as is S&box itself):

- Wiring Tool is equivalent to G-Wiremod's non-Adv version, with basic Debugger and Gate spawning functionalities too
- Outputs: Buttons, GPS, Gyroscope, Ranger, Speedometer, and a Wire Keyboard (effectively a Pod Controller with a builtin vehicle)
- Inputs: Thrusters, Lights, Constraint Controllers, HardLight Bridge, Number Screen, RT Camera/Screen, Forcer
- Gates: the basic arithmetic/logic/constant

Message Nebual on Discord with any questions about contributing! See [todos](https://github.com/wiremod/wirebox/projects/1) for ideas.

## Setup

Wirebox is an addon intended to be used with on top of [SandboxPlus](https://github.com/Nebual/sandbox-plus), a fork of FP's Sandbox gamemode, modified to be more extendable for addons and have more critical tools and utilities.

Still tbd how best to do addons as of the Scene system. For now:

#### Windows
```
# in the root directory of your game project
git submodule add https://github.com/wiremod/wirebox External\wirebox

mklink /J Code\wirebox External\wirebox\Code\wirebox
mklink /J Libraries\WireLib\Code External\wirebox\wirelib\Code
mklink /J Assets\spawnlists\wirebox External\wirebox\Assets\spawnlists
mklink /J Assets\entity\wirebox External\wirebox\Assets\entity\wirebox
mklink /J Assets\materials\wirebox External\wirebox\Assets\materials\wirebox
mklink /J Assets\models\wirebox External\wirebox\Assets\models\wirebox
mklink /J Assets\particles\wirebox External\wirebox\Assets\particles\wirebox
echo External/ >> .gitignore
echo Code/wirebox/ >> .gitignore
echo Assets/*/wirebox/ >> .gitignore
```

#### Linux
Could use submodule + symlinks (which can be committed to git as symlinks)


## Developing

Often the base Sandbox gamemode isn't extendable enough; send PR's to enhance flexibility to [SandboxPlus](https://github.com/Nebual/sandbox-plus).

Hotreloading is neat, and generally works well - limitations include:
- seems a bit less reliable for non-host players, though often works
- some Model properties don't reload, such as Prop breakability
- occasionally a hotreload fails and you get error spam about prediction or identical sounding types not being compatible - just restart the map when that happens

# Wirelib

Wirelib is a separate Library addon, intended to be a lightweight set of interfaces (eg. `IWireInputEntity`) for wire-compatible third party addons to implement, without needing to depend on Wirebox directly. This is be used by the Stargate addon to implement optional Wire support, which would have no gameplay impact unless Wirebox was also enabled.
