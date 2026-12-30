# Wirebox for s&box

Wirebox lets you build working circuits in s&box. You can put a speedometer
on a car, rig up a security camera, or use a button to switch a light bridge
on and off.

Each device has **outputs** (what it sends) and **inputs** (what it responds
to). A **gate** sits between devices and does something with the signal, like
adding two numbers together.

## Install from source

1. Install s&box, then clone Wirebox:

   ```sh
   git clone https://github.com/Metastruct/wirebox.git
   ```

2. Choose your gamemode in [`wirebox.sbproj`](wirebox.sbproj):
   - **Meta Construct:** leave `Metadata.ParentPackage` set to `metastruct.sqbox`.
   - **Base Sandbox:** change that line to `"ParentPackage": "facepunch.sandbox"`.
3. Open `wirebox.sbproj` in the s&box editor, load [`Assets/test.scene`](Assets/test.scene)
   and press **Play**.
4. Open the spawn menu and go to **Tools → Wirebox**.

Wirebox has been play-tested in Meta Construct. We've checked the base Sandbox
APIs against the source, but haven't play-tested that gamemode yet.

## Your first circuit: one button, two inputs

Let's make a screen show `2` while you hold a button and `0` when you let go.

1. Place a **Wire Button** with **Toggle Mode** off, a **Wire Gate** set to
   **Add**, and a **Wire Digital Screen**.
2. Open the context menu. Connect **Pressed** on the button to **A** on the
   gate. Connect **Pressed** again, this time to **B**.
3. Connect **Out** on the gate to **Value** on the screen.

```text
                    ┌── A ┐
Button · Pressed ───┤     ├── Add · Out ──▶ Screen · Value
                    └── B ┘
```

Hold the button. Both inputs receive `1`, so the gate sends `1 + 1 = 2` to
the screen. Release it and both inputs go back to `0`.

## When to use the Wiring tool

The **context menu** is a good starting point for switches and numbers.
Use **Wiring** when you need more gate inputs or want to send text, vectors
or a reference to another device. Pick one wiring method per input.

With Wiring, **start at the receiving end**. Click the input you want to
control, then click the output that should control it.

### Example: set up a security camera

1. Mount a **Wire Camera** on a wall. The lens points away from the wall.
2. Place a **Wire Camera Screen** where you want to watch the feed.
3. With **Wiring**, click **Camera** on the screen, then **Self** on the camera.
   If you're using the context menu, connect the two **Camera** ports instead.

The screen shows **NO SIGNAL** until it's connected. Use **FOV** on the camera
to change how much you can see and **FPS** on the screen to set its refresh
rate. The feed updates while you're within 1,024 units of the screen.

## Controls

| While using… | Control | What it does |
| --- | --- | --- |
| A placement tool | Left-click / right-click | Weld to the surface / place a loose prop |
| A placement tool | Reload | Rotate the preview 90° |
| A placement tool | Hold Snap | Align to the toolgun grid |
| Wiring | Scroll or right-click | Cycle through ports |
| Wiring | Reload | Cancel a selection, or disconnect the highlighted input if nothing is selected |
| Wiring | Middle mouse | Switch to Wire Gate |
| Wiring | Run + middle mouse | Switch to Wire Debugger |
| Wire Gate or Wire Debugger | Middle mouse | Return to Wiring |
| Wire Gate | Left-click an existing gate | Change its type and keep matching input connections |
| Wire Gate | Run + left-click | Place a new gate on top of an existing one |
| A Constant gate | Use / Run + Use | Increase / decrease the value by one |

Middle mouse is the default **Tool Menu** binding.

### Choosing a model

Pick a thumbnail in the tool settings or enter a `.vmdl` path. The model
must be available in your gamemode and have physics. Otherwise, Wirebox
uses the tool's default model.

## Troubleshooting

- **Can't find Wirebox?** Check `Metadata.ParentPackage`, reopen the project
  and look for `.csx` errors in the editor console.
- **A circuit isn't responding?** Select **Wire Debugger** and click a device
  to watch its inputs and outputs. Start at the button or sensor and follow
  the signal until you find the first value that doesn't change.
- **Tools stopped responding after a script edit?** If the console says
  “The script closure is no longer current,” stop and restart Play.
