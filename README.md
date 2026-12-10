# GTW Level Editor

An in-game level editor for **Get To Work**, as a BepInEx 5 plugin. Build a course out of curved ramps, platforms, launchers, cogs, pendulums and moving pieces. Then press one key to play it with the game's own physics, camera, grabbing and respawns.

- Free-form spline ramps: flat, gutter, half-pipe, quarter-pipe or walled, with banking and loops.
- The game's launchers rebuilt for the editor: the slingshot, the wall slingshot and the giant cog.
- Moving platforms, pieces rotating around a shared pivot, and swinging pendulums.
- Slippery (ice) and Sticky surfaces.
- The game's own materials (wood ramp, concrete, bricks, steel, gold and more) on platforms, wedges, cylinders, spheres, ramps and signs.
- Start, checkpoints, finish with a timer and best time, kill zones and a kill height.
- Move / rotate / scale handles along the world's axes or the piece's own, box selection of several pieces, undo and redo, copy and paste.
- Building tools: line pieces up, spread them out evenly, mirror them, and make rows, stairs and rings of copies.
- A list of every piece, with names, saved groups, and hiding and locking pieces while you edit.
- Prefabs: save a set of pieces once and place it in any level.
- Levels save as single JSON files that are easy to share.

Custom levels run in an empty Doinkler world, and **the game's saves are switched off while one is running**. Your own progress, positions and times are never touched.

## Installing

You need Get To Work with [BepInEx 5](https://github.com/BepInEx/BepInEx) installed.

1. Download `GTWLevelEditor.dll` from the [latest release](https://github.com/Dullfin/gtw-level-editor/releases/latest) and put it in `Get To Work\BepInEx\plugins`. Or build it yourself (see [Building](#building)), which copies the DLL there for you.
2. To get the example levels, open the Level Editor menu in game, click **Import level…** and pick the files from `Example-Levels.zip` in the release, or from [`Levels/`](Levels). You can also copy them into `Get To Work\BepInEx\LevelEditor\Levels\` yourself.

## Included levels

| Level | What it is |
|---|---|
| **Demo Course** | A short tour of every object type: ramps, a launcher, a wall launcher, a cog, bumpers, a jump pad and a kill zone. The editor's scripted demo builds this course live. |
| **Clockwork Spire** | A vertical course about 2–3 minutes long. It starts with a corkscrew drop to the canyon floor, then a pendulum bridge. Two launchers climb a cliff, and a third fires you into a ramp that throws you onto an ice summit. A cog flings you into a long plunge. A loop leads to a kicker with a jump pad for the final leap onto the finish. It has two checkpoints. |

## Getting started

1. On the title screen, click **Level Editor** (below The Doinkler Portfolio and The Doinkler Special).
2. Pick a world for the sky and lighting (Farm, Hotel, Stairwell, City Sky, Sky or Space), then click **New level**, or **Play** / **Edit** a saved level.
3. You start in the editor, flying. Place objects at the crosshair.
4. Press **F8** to play: you spawn on the Start pad and the timer starts. Press **F8** again to go back to editing.
   - **Shift+F8** plays from where you are instead: from your character while flying, or from the camera in mouse mode, facing the way you look. A selected checkpoint's panel has **Play from this checkpoint**. These are practice runs: the time isn't kept as a best, and the game's Restart takes you back to the Start pad for a real run.
   - **T** while playing takes you back to the last checkpoint you reached (the Start pad before any), with the timer still running. Change the key in the Controls tab.
   - The timer panel counts **respawns** on the line below the personal best: each time you go back to a checkpoint this run (the respawn key, a kill zone or the kill height). A restart sets it back to 0, and the finish message says how many there were. Turn it off in the Controls tab.
5. Leave from the pause menu by quitting to the title screen.

In play mode, the game's own timer panel shows the level's name, the run time and a single **Personal Best** row underneath (in place of the game's File 1–6 rows). The time turns green when you reach the Finish. The game's Restart key starts a new run: back to the Start pad with the timer at zero. Personal bests are kept per level name in `BepInEx\LevelEditor\PersonalBests.json`. The panel follows the game's own timer settings; if you've switched the timer off there, a plain timer shows at the top of the screen instead.

The editor has two modes:
- **Flying** (the default) is for building: fly around and place things at the crosshair.
- **Mouse mode** (**Tab**) shows the cursor and the side panel. Use it for fine-tuning: select objects, drag their handles and edit exact values. Hold right mouse and use WASD to fly the camera around. When you leave mouse mode, you carry on flying from where the camera ended up.

The bar at the top of the screen shows a few common objects (Platform, Ramp, Wedge, Jump pad, Bumper, Launcher, Checkpoint) and **All objects**, which opens the panel's **Place** tab. The Place tab shows every object as a picture, grouped into Shapes, Gameplay and Markers, with its key; click one to pick it. Under **Top bar** in that tab you choose which objects are pinned to the bar. The number keys pick any object, pinned or not, and you can change them in the Controls tab under **Choosing objects** (hold Shift while pressing the new key to make it a Shift key).

**Placing in mouse mode:** pick an object from the top bar, the Place tab or its key, and it follows the mouse. Left-click places it and keeps the next one ready; Q/E turn it, R/F tilt it, T resets the turn, [ and ] change launch speed. Right-click without dragging, or click the lit object again, to stop placing (right-drag still looks around). Ramps are drawn point by point, as in fly mode: click to add points, the wheel sets the next point's height (Shift: width, Ctrl: distance), Q/E bank, Backspace or Ctrl+Z removes the last point, and Enter or clicking the last point again finishes. While drawing a ramp the wheel shapes it instead of moving the camera. Right-click drops a half-drawn ramp; a second right-click stops. Switching to fly mode keeps a half-drawn ramp so you can carry on there.

## Controls

These are the default keys. To change them, open the panel's **Controls** tab and click a key, then press the new one (Esc cancels). Each action can have two keys; **+** adds a second one and **×** clears it. A warning shows when two actions that work at the same time share a key, and **Reset all keys** puts the defaults back. The Controls window always shows your current keys. Ctrl shortcuts keep Ctrl, and the number keys always choose objects.

### Flying

| Key | Action |
|---|---|
| Move controls | Fly |
| Space / Left Alt | Fly up / down |
| Left Shift | Fly faster |
| 1 to 0 | Platform, Ramp, Wedge, Cylinder, Sphere, Jump pad, Bumper, Launcher, Wall launcher, Cog launcher |
| Shift + 1 to 6 | Checkpoint, Start, Finish, Kill zone, Pendulum, Sign |
| Left mouse | Place the object |
| Right mouse | Pick up the object you're aiming at, to move it |
| Delete | Delete the object you're aiming at |
| Q / E | Turn 15° |
| R / F | Tilt 15° |
| T | Reset rotation and distance |
| Mouse wheel | Resize (Shift: height only; Ctrl: pull the object closer or push it further away; it floats at that distance unless something nearer is under the crosshair) |
| [ / ] | Lower / raise the launch speed of a jump pad, bumper or launcher (Shift: steps of 5) |
| G | Toggle snapping. It's off by default, so placing and dragging are smooth. When on, pieces lock flush against nearby objects' faces and line up with their edges and centres (those objects light up blue). On axes with nothing nearby they snap to the grid, shown as a faint grid around the piece. Pieces resting on a surface keep their height. Turns snap to 15°. Set the grid size (0.25 / 0.5 / 1 / 2 m) and object snapping in the Controls tab |
| H | Hide or show your character, so it doesn't block the view |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Ctrl+D | Pick up a copy of the aimed object |
| Ctrl+C / Ctrl+V | Copy the aimed object / hold a copy to place |

### Drawing ramps (key 2)

Click to drop points, and the track bends smoothly through them. A preview follows the crosshair.

| Key | Action |
|---|---|
| Left mouse | Add a point. Click the last point again to finish |
| Enter | Finish the ramp |
| Backspace / Ctrl+Z | Remove the last point |
| Mouse wheel | Raise / lower the next point (0.5 m steps) |
| Shift + wheel | Width of the next point |
| Q / E | Bank the next point by 5° (Shift: 15°) |
| T | Reset height, bank and distance |
| Ctrl + wheel | Pull the next point closer or push it further away. It floats at that distance unless something nearer is under the crosshair |

Start a ramp on the end of another ramp (the marker turns green) and it continues smoothly with the same width and bank.

A selected ramp's panel has:
- **Shape:** Flat, Gutter, Half-pipe, Quarter-pipe or Walls, plus the wall height or gutter depth.
- **Thickness.**
- **Free twist:** lets the track roll with the curve. Turn it on for loops. Leave it off for turns and spirals, so the track's top side keeps facing the sky.
- **Points:** each point's exact position, width and bank. You can also insert or delete points.

### Mouse mode (Tab)

| Key | Action |
|---|---|
| Left click | Select an object (click empty space to deselect) |
| Left drag | Draw a box to select every piece whose centre is inside it (hold Shift to add to the selection) |
| Shift+click | Add a piece to the selection, or take it out |
| Alt+click | Select one piece of a saved group on its own |
| Ctrl+A | Select everything |
| W / E / R | Move / rotate / scale handles |
| Drag an arrow, ring or box | Move along an axis, rotate, or scale. The yellow square moves along the ground; the white centre box scales evenly |
| X | Switch the handles between World and Local (see below) |
| Drag a ramp's white points | Reshape the ramp (hold Shift to move a point up or down) |
| Click a ramp point | Put the handles on that point: W moves it along an axis or the ground, E's ring banks it, R's handle sets its width. Click the ramp itself to get the whole-ramp handles back |
| Delete | Delete the chosen ramp point, or the selected object or pieces |
| Hold right mouse | Look around. While holding it, W / A / S / D fly the camera, Q / E (or Space) go down / up, and Shift goes faster |
| Mouse wheel | Move the camera forward / back |
| F | Frame the camera on the selection |
| H | Hide or show your character |
| Ctrl+Z / Ctrl+Y | Undo / redo (panel edits included) |
| Ctrl+D | Duplicate the selection |
| Ctrl+C / Ctrl+V | Copy / paste |
| Ctrl+G / Ctrl+Shift+G | Group the selection / take it out of its group |

**Selecting several pieces:** every selected piece gets an outline. The last one you picked has a yellow outline and carries the handles: moving it moves the whole selection, and rotating it turns the rest around it. Scaling works on one piece at a time. The panel shows **Copy**, **Duplicate** and **Delete** for the group, and the settings the pieces share: colour, **Use the game's model**, launch speed, surface (with the ice sliders), and motion with its main values. A setting only shows when every selected piece has it. Where the pieces' values differ, it shows **—**; setting it gives every piece that value. The − and + buttons change each piece from its own value, so differing values stay apart. A quick run of changes, such as typing a number or dragging a slider, is one undo step. Each moving piece keeps its own pivot. Ctrl+C copies the whole selection. Ctrl+V pastes it beside the originals in mouse mode, or on the surface under the crosshair while flying, so you can reuse a section anywhere, even in another level. A level only has one Start, so a copied Start isn't pasted.

**World or Local handles.** Press **X**, click the **Axes** button beside the object bar, or use **Handles** in the Controls tab, to choose which way the handles point. **World** (the default) lines the move arrows, the scale handles and the rotate rings up with the world's X, Y and Z. **Local** lines them up with the selected piece's own axes, so on a tilted launcher the blue arrow runs along its track, and on a tilted platform the yellow square slides across its surface. With snapping on, a handle that lines up with the world snaps as usual; a tilted one moves in whole grid steps. In World mode, a scale handle changes whichever of the piece's sizes lies closest to that world axis. Moving or rotating a selection of several pieces works the same in both modes.

**Arrange.** With two or more pieces selected, the panel's **Arrange** section has:
- **Line up:** for X, Y or Z, move every piece so its low side, middle or high side lines up with the selection's lowest side, middle or highest side. On Y these are **Bottoms**, **Centres** and **Tops**.
- **Spread out evenly:** space the pieces' centres evenly along X, Y or Z. The first and last pieces stay where they are, so you need three or more.
- **Mirror:** flip the pieces to the other side of the selection's centre, along X or along Z. Choose **Make mirrored copies** to keep the originals and add flipped copies, or **Flip these pieces** to flip them where they are. Turns, ramp curves and banking, launch directions, cog spins and camera points, and motions are all mirrored. Sizes can't be negative, so each piece is turned to its mirror image rather than turned inside out. That's exact for every editor piece, but the game's props and game ramps aren't flipped: a prop that isn't the same on its left and right keeps its own shape.

**Array.** The **Array** section makes copies of the selection, one piece or several. Set how many **Copies**, the **Offset** each copy moves from the one before, and a **Turn** each copy adds, around the X, Y or Z axis through a point: the selection's centre, or a point you type in. For stairs, select one step and use Offset Y 0.5, Z 1 and no turn. For a ring of bumpers, select one bumper, set Offset to 0 and Turn to 30° around Y, and type the ring's middle as the point; **Spread the turn round a full circle** works out the turn for you. Moving pieces keep their motion, turned to match. The copies are placed in one undo step and become the selection, so you can move them straight away or make another array from them. The Start isn't copied, since a level has only one.

**Prefabs:** to reuse a piece or a whole section in other levels, select it (drag a box around several pieces) and press **Save as prefab…** in the panel, or open the **Prefabs** tab. Name it and press **Save prefab**. The Prefabs tab shows your prefabs as a grid of pictures, drawn from each prefab when you open the tab. In any level or world, click a picture to place a copy on the surface in the middle of your view. The copy is selected, so you can drag or turn it into place, and Ctrl+Z removes it. **New folder** makes a folder in the one you have open. Click a folder to open it, and use the path above the grid to go back. New prefabs are saved into the open folder. Each tile's **...** button renames it, moves a prefab to another folder, or deletes it. Deleting moves the file or folder to the Recycle Bin. Prefabs are saved in `Get To Work\BepInEx\LevelEditor\Prefabs\`, one JSON file each, with folders as ordinary folders, so you can share them like levels. The Start isn't saved in prefabs, since a level has only one.

**Pieces, hiding and locking.** The panel's **Pieces** tab lists every piece in the level. Type in the search box to find pieces by name or kind. Click a row to select that piece, or Shift+click to add it to the selection. Double-click a row, or press **F** in mouse mode, to move the camera so the selection fills the view. Each row has two buttons on the left:
- **The eye** hides the piece while you edit, so you can reach pieces behind or inside it. A hidden piece isn't drawn and can't be clicked or aimed at. In play mode it's there as normal.
- **The lock** protects the piece: it can't be clicked, box-selected, moved or deleted in the world. You can still select it in the list and change its settings in the Object tab.

To give a piece a name, type it in the **Name** box at the top of its Object tab. The list shows the name instead of the kind, such as "Checkpoint 2" or "Last jump".

**Saved groups.** Select several pieces and press **Ctrl+G**, or **Group…** in the panel, then type a name. A group is saved with the level. Clicking any piece of a group in the world selects the whole group, so it moves as one; Alt+click selects just the piece you clicked. In the Pieces tab a group is a folder row: click it to select the group, click its arrow to fold it, and press **Rename** to rename it. **Ctrl+Shift+G** (or **Ungroup**) takes the selected pieces out of their group. Copies (paste, duplicate and prefabs) get a group of their own, named after the original with "copy" added, so they don't join the original group.

The panel has five tabs:
- **Object:** the selected object's name (optional) and settings, in sections you can fold open and closed: **Transform** (position, rotation, size), **Shape** (a cylinder's hollow, a wedge's slope curve, a ramp's shape and points, a sign's text), **Gameplay** (launch speed, travel, spin, the cog's camera, surface), **Look** (colour, texture, the game's model) and **Motion**. A piece only shows the sections it uses. Click a section's title to open or close it. A closed section shows a short summary, such as its colour and texture. The panel remembers which sections are open until you quit the game. Each open section with tips has a round **i** button: press it to show or hide them. **Duplicate** and **Delete** sit at the top, beside the object's kind, so they're always in reach. Selecting an object switches to this tab.

**Textures.** Platforms, wedges, cylinders, spheres, ramps and signs can use the game's own materials. Pick one from the tiles in the **Look** section, under **Colour**, or press **None** for plain colour. The list: Wood ramp, Hardwood floor, Concrete floor, Rough concrete, Tiled concrete, White bricks, Office wall, Corrugated steel, Steel, Old steel, Painted metal, Gold, Ancient gold, Black plastic and Grey grid. Any of the game's grid textures the world has loaded, such as GridOrange512, follow them. Each comes with its surface detail (normal map) and how metallic and shiny it is, and loads from the game's files the first time it's used, so it works in every world. The texture keeps its size however you stretch the piece, so it lines up across pieces. Picking a material sets **Texture m**, how many metres one repeat covers, to that material's natural size; change it to suit. The colour tints the material: a new one starts on white, so it looks as it does in the game. With several pieces selected, the panel's **Surface texture** section puts a material on all of them at once.
- **Level:** the level's name, Save, New, the kill height, **Check level** with the level's size, and your saved levels to load.
- **Prefabs:** save the selection as a prefab, and place, organise into folders, rename or delete your prefabs.
- **Pieces:** every piece in the level, with search, hiding, locking and groups (see above). While this tab is open, selecting a piece in the world highlights it in the list instead of switching to the Object tab.
- **Controls:** every control, plus display options: show or hide the Controls window, the docked layout, hiding your character, jump arcs for every pad, and an editor timing readout (frame rate and how much of each frame the editor takes).

Drag the X / Y / Z letters left or right to change a value smoothly (hold Shift for fine changes), or type an exact number.

**Layout.** By default the editor uses a docked layout: the object bar sits in a toolbar across the top, the panel is fixed down the right side, and the game view fills the rest. Drag the divider between the game view and the panel to change the panel's width. Turn off **Docked layout** in the Controls tab for the floating panel instead; drag its bottom-right corner to resize it.

**Controls window.** The floating Controls window shows the keys for what you're doing. Close it with its × button, and reopen it from the Controls tab.

**Check level.** The Level tab's **Check level** card shows how big the level is: the number of pieces of each kind, and how many triangles the editor draws for them. If a level has more than 1,500 pieces or 2 million triangles, it warns you that the level may run slowly on some PCs. Press **Check level** to look for common mistakes:

- no Start, or no Finish;
- a Start, Finish or checkpoint below the kill height (when the kill height is on);
- pieces that are entirely below the kill height, where nobody can reach them;
- two identical pieces in the same spot (same kind, position, rotation and size), usually from an extra click or a paste;
- game props, game ramps, textures or game models that this PC doesn't have, which show as plain boxes or plain colour here;
- pieces more than 2 km from the Start, where the physics and camera can get jittery.

Each problem has a **Show** button that selects the piece and moves the camera to it. You stay on the Level tab, so you can go down the list. The check only runs when you press the button, so press it again after fixing things.

## Objects

- **Platform, Wedge, Cylinder, Sphere, Ramp:** solid ground you can roll on and grab. Each one's surface can be:
  - **Normal.**
  - **Slippery:** no grip, so you can't roll up it. Three sliders set how much of the main game's handling you keep on it, saved with each object: **Friction** (0% by default), **Steering** and **Air drag** (both 100%, as in the main game). Grabbing works exactly as in the main game.
  - **Sticky:** grab it to stick on, even upside down.
  - **Jump pad:** throws you off at the launch speed, so any platform, cylinder, sphere, wedge or ramp can be a jump pad. Tilt it to aim. Platforms, cylinders and spheres have a **Launch zone** slider (0–3 m, 0.6 m by default): an orange box above the top that throws you before you touch the surface. Wedges and ramps, or a zone set to "off", bounce you on contact.
- **Hollow cylinder:** tick **Hollow** on a selected cylinder to make it an open tube you can roll through, and set its wall thickness. Size X / Z set the outside diameter and Y the length; rotate it to lie it on its side. Tick **Cut through platforms** under it and the tube cuts a hole in any platform it passes straight through, so you can roll through the tube. The tube has to run along one of the platform's axes, and its opening has to fit inside the platform.
- **Curved wedge:** a selected wedge's **Slope curve** bends its slope in (concave: a smooth run-up, like a quarter pipe) or out (convex: a rounded hill). With the Scale handles (R), drag the pink handle on the slope's edge, or use the slider in the panel. Size Y and Z still set the height and length.
- **Launcher:** the game's slingshot. Roll onto the orange carriage and hold Grab. It locks you on, shoots along its arrow and throws you at its launch speed. Tilt it with Rotation X. The panel sets the travel and launch speed, and a yellow line previews the path while editing.
- **Wall launcher:** the same slingshot mounted on a wall.
- **Cog launcher:** the game's giant spinning cog. Grab it to ride it, and let go to fly off with its speed. Negative spin turns it the other way.
  - While you ride it, the camera holds still behind and above the cog, as it does on the game's cogs. By default it picks that view itself. Set **Riding camera** to **Custom point** to choose it: drag the blue camera marker, or press **Use my view** to put the camera where you are. A distance slider moves it closer or further away. It always looks at the cog's centre and turns with the cog's rotation.
- **Pendulum:** the swinging pendulum from Doinkler 4-5. It hangs from the point you place it. The bob is sticky, so you can ride it.
- **Sign:** a board with text on it, for directions, warnings or a message at the finish. Type the text in the panel (new lines are kept) and pick its colour. The text fits itself to the board, so stretch Size X / Y to give it more room; **Text size** keeps it smaller than that. Untick **Show the board** for floating text you pass straight through, and tick **Text on the back too** for a sign readable from both sides. Tick **Monospace** for ASCII art: every character is the same width and lines stay as typed, so pictures keep their shape; two signs of the same size holding art of the same width line up when stacked. It uses the game's own UI font. Turn it with Rotation Y, or the turn keys while placing.
- **Jump pad:** launches you along its up direction.
- **Bumper:** pushes you away from its centre. Jump pads and bumpers use the same maths as the game's own.
- **Start / Checkpoint / Finish:** where you spawn, where you respawn, and where the timer stops. They're only visible while editing. In play mode they're invisible and you pass straight through them, so place them on the ground the player rolls over.
- **Kill zone:** respawns you at the last checkpoint. It's only visible while editing. Levels also have an optional kill height.

**Jump arcs.** While editing, the selected jump pad, cog launcher, or platform, cylinder, sphere or wedge with the Jump pad surface shows a yellow arc: the path you'd fly along when it throws you. The piece you're about to place shows its arc too. The arc uses the game's own gravity and air drag, and assumes you arrive at a standstill and don't steer. It ends with a dot where you'd hit another piece, or after 4 seconds, or below the kill height. A jump pad or Jump pad surface throws you straight out of its top (out of the slope, on a wedge). A cog's arc starts at the top of the wheel, at the speed of its rim, as if you let go there. Ramps with the Jump pad surface, and bumpers, have no arc, since where they send you depends on where you hit them. To see the arcs of every pad at once, tick **Show jump arcs for every pad** in the Controls tab.

### Moving pieces

Platforms, wedges, cylinders, spheres, ramps, jump pads, bumpers and pendulums can move in play mode. Select one in mouse mode and choose a **Motion**:

- **Move:** travels by an offset and back, with a travel time and a pause at each end.
- **Rotate:** turns around a pivot and axis. Pieces that share the same pivot, axis and speed turn together as one assembly, like Doinkler 6-1. **Copy motion** / **Paste motion** shares the settings.
- **Swing:** swings around a pivot with an angle and a period.
- **Start offset** (0–1) staggers the timing of identical pieces.

While editing, paths are drawn in blue. In play mode, standing on a moving piece carries you, and you keep its momentum when you leave.

## The game's own art

The editor can use the game's own art, read from the game's files on your PC. Nothing from the game is included in the mod or shared with levels, so each player reads it once from their own copy. Everything read is kept in `Get To Work\BepInEx\LevelEditor\GameArt\`.

When you open a level that uses game art this PC hasn't copied yet (props, game ramps, copied surfaces or the game's models), the editor offers to copy it: in the panel while editing, or at the top of the screen while playing (press Esc for the buttons). Once it's done, those pieces switch from plain boxes to the real thing.

- **Surfaces.** The texture picker lists the game's materials (wood ramp, concrete, bricks, steel, gold…). **Copy the game's art (one time)** adds the ones that only exist inside its levels: the Doinkler dev grid, yellow grid, marble, carpet, concrete walls and more. It loads each level hidden for a few seconds, about a minute in all.
- **Game props.** The same copy adds the game's furniture (office chairs, sofas, tables, doors, traffic cones, buildings…) to the Prefabs tab's **Game props**. Click one to place it.
- **Game ramps.** **Read the game's ramps and models** in the Prefabs tab reads the game's ramp kit straight from its level files in a few seconds: tri ramps, pipe jumps, quarter, half and full pipes, loops, berms and more. Pieces are grouped by family. A number on a tile means that piece comes in several shapes; click it to choose one. They're solid along their real shape, so you can ride inside pipes, and take surfaces, colours and textures like the editor's own shapes.
- **Real models.** The same read lets the bumper, jump pad, both launchers, the cog and the pendulum's bob wear the game's own models. They're off by default: tick **Use the game's model** in a piece's Object tab to switch it on. It only changes the look; the size, collision and adjustable values (launch speed, travel, spin, swing) stay the editor's.

A level that uses this art shows it on any PC that has read it; elsewhere, props and ramps show as plain boxes and copied surfaces as plain colour, until that player reads it too.

## Saving and sharing levels

Levels are saved as JSON in `Get To Work\BepInEx\LevelEditor\Levels\`, one file per level. Saving writes a new file before replacing the old one, so a crash can't leave a broken level, and the previous version is kept beside it as `<name>.json.bak`.

**Unsaved changes.** The Level tab shows **unsaved •** after the world's name, and **Save •**, while the level has changes that aren't saved. Loading another level or starting a new one asks first (**Save, then continue**, **Discard changes** or **Cancel**). Unsaved changes are also autosaved every two minutes to `Levels\.autosave\`, and when you quit to the title screen or open another level from the Esc menu. The next time you open that level, the top of the panel offers to **Restore** them (Ctrl+Z goes back to the saved version) or **Discard** them. The title screen's Level Editor menu manages them:

- **Export** (on a level's row) saves a copy of the level file wherever you choose, ready to send to someone.
- **Import level…** picks a level file and adds it to your saved levels. If you already have a level with that name, the import gets " (2)" added to its name.
- **Delete** (on a level's row, then confirm) moves the level file to the Windows Recycle Bin, so you can still restore it.
- **Open levels folder** opens the folder in Explorer.

Inside a custom level, the game's Esc menu has two buttons of its own:

- **Save level** (in place of Save Splits) saves the level you have open, the same as Save in the editor panel.
- **Level select** lists your saved levels. **Play** or **Edit** closes the menu and opens that level in the current world. Save first: loading another level replaces the one you have open.

Files saved by versions before 0.4 contain no objects (an old bug lost them on save), so they open as empty levels.

## Settings

`Get To Work\BepInEx\config\com.Dullfin.GTWLevelEditor.cfg`:

| Setting | Default | What it does |
|---|---|---|
| `Keys/ToggleEditor` | F8 | Switch between editing and playing |
| `Keys/TogglePanel` | Tab | Mouse mode and the panel |
| `Keys/<action>` | see Controls | Every other editor key (`Snap`, `TurnLeft`, `CameraUp`…): one or two Unity key names separated by a comma, e.g. `Delete, Backspace` |
| `Editor/UiScale` | 1 | Editor UI size. The UI already scales with screen height, so it looks the same at 1080p and 4K. Raise it to make the UI bigger |
| `Editor/PanelSize` | 440 × 640 | Size of the floating panel (drag its bottom-right corner to change it). The width is also the docked panel's width (drag the divider) |
| `Editor/DockedLayout` | true | Toolbar on top, panel docked on the right, game view in the rest. Also in the Controls tab |
| `Editor/ShowControlsWindow` | true | Show the floating Controls window. Close it with its ×; reopen it from the Controls tab |
| `Editor/FlyVerticalSpeed` | 8 | Fly up / down speed in m/s |
| `Editor/GridSnap` | false | Start with snapping on (also G in game) |
| `Editor/GridSize` | 0.5 | Snapping grid size in metres |
| `Editor/SnapToObjects` | true | While snapping, lock pieces against nearby objects' faces, edges and centres |
| `Editor/ShowAllJumpArcs` | false | Draw the jump arc of every jump pad, Jump pad surface and cog while editing, not only the selected one. Also in the Controls tab |
| `Editor/HidePlayerInEditor` | false | Hide your character while editing (also H in game, or the panel checkbox) |

## Building

```powershell
dotnet build -c Release
```

The project compiles against the game's own DLLs and BepInEx's core DLLs, so no NuGet packages are needed. It expects the game in the default Steam folder.
- `-p:GameDir="D:\Games\Get To Work"`: use a different game folder.
- `-p:DeployToGame=false`: build without copying the DLL into `BepInEx\plugins`.

Close the game before building, or the copy fails because the DLL is in use.

### Project layout

| Folder | What's in it |
|---|---|
| `src/Plugin.cs` | The BepInEx entry point: settings and Harmony patches |
| `src/Game/` | Hooks into the game: loading an empty Doinkler world, the player and camera, blocking saves, slippery physics, the Esc menu's Save level and Level select |
| `src/Level/` | The level data and its JSON format |
| `src/Objects/` | Placed objects in the world: shapes, ramps, launchers, moving pieces, hollow tubes and the holes they cut |
| `src/Editor/` | The editor itself: placing, handles, ramp drawing, motion, the panel, theme and the scripted demo |
| `src/Title/` | The title screen button and the Level Editor menu's import, export and delete |
| `Levels/` | Example levels |

## Limitations

- Objects are simple shapes, not the game's own models.
