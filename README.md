# CSG Studio

CSG Studio is a 3D modelling application built with Unity. It lets you create complex objects by combining and cutting simple shapes such as spheres and boxes using **constructive solid geometry (CSG)**.

You can build a model by connecting cards (Visual Programming) in a visual workspace, see the result in an interactive 3D preview, viewed with pixel-art rendering, and export your finished geometry. No programming is required to use the application.

## 1. Quick start

### Requirements

- [Unity Hub](https://unity.com/download) and Unity Editor **6000.6.7f1 (Unity 6.6)**, the version used by this project.
- [Git](https://git-scm.com/downloads), which Unity needs to download one of the project's packages. Make sure Git is available on your system before opening the project.

### Run the application in Unity

1. Clone this repository.
2. Open **Unity Hub** and sign in. Under **Installs**, install Unity 6000.6.7f1 if it is not already installed.
3. Under **Projects**, choose **Add** → **Add project from disk** and select the `My project` folder. This is the folder containing `Assets`, `Packages` and `ProjectSettings` (if these are directly inside your downloaded repository, select that folder instead).
4. Open the project and wait for Unity to finish downloading packages, importing assets and compiling scripts. The first launch may take a few minutes.
5. In Unity's **Project** panel, open **Assets → Scenes** and double-click [SampleScene](Assets/Scenes/SampleScene.unity).
6. Select the **Game** tab. For a larger workspace, choose **Play Maximized** in the Game view toolbar before starting.
7. Click the **Play** (▶) button at the top of the Unity Editor. CSG Studio will open automatically in the Game view.

To exit, click the Play button again. **Save your model using the application's Save button before leaving Play Mode.** Your modelling work is not automatically saved by Unity.

### Build a standalone application

You can also create an application that runs without opening Unity.

1. In Unity, open **File → Build Profiles**.
2. Select your target platform, such as **Windows** or **macOS**.
3. Select an existing build profile, or choose **Add Build Profile** to create one.
4. Check the **Scene List** and make sure `Assets/Scenes/SampleScene.unity` is included and enabled. If it is missing, open SampleScene and click **Add Open Scenes** in the Scene List.
5. Click **Build**, and choose a new output location (for example, create a `Builds` folder outside the Assets folder). Alternatively, click **Build and Run** to launch the application automatically after building.
6. Once the build is finished, open the generated `.exe` on Windows or `.app` on macOS. On Windows, keep the executable and its accompanying files together.

For more information, see Unity's [Build Profiles guide](https://docs.unity.com/en-us/engine/6000.6/manual/building-and-publishing/build-settings/create-build-profile) and [scene list guide](https://docs.unity.com/en-us/engine/6000.6/manual/building-and-publishing/build-settings/build-profile-scene-list).

## 2. Getting familiar with the interface

The application has three main areas:

- **Top toolbar:** New, Save, Import, Add and Export OBJ.
- **CSG tree (left):** Create, connect, organize and edit shape cards (also called nodes).
- **3D preview (right):** Inspect the result of your model and change its visual style.

The status bar below the CSG tree provides instructions and reports errors.

### Create your first model

1. Right-click an empty space in the CSG tree and choose **Sphere**.
2. Right-click again and choose **Box**. Set the box's **Position X** to `0.75` so that it partially overlaps the sphere.
3. Add a **Union** operation card from the same right-click menu.
4. Drag the sphere's **Output** socket on its right edge to the Union's **Left** input.
5. Drag the box's output to the Union's **Right** input.

The two shapes are now combined into one object in the 3D preview. You can still edit either original shape and see the combined result update.

### Available shapes and operations

| Card | What it does |
| --- | --- |
| Sphere | Creates a round shape. Change its radius to resize it. |
| Box | Creates a rectangular solid. Set its width, height and depth using Size. |
| Union | Combines two shapes into one. |
| Intersect | Keeps only the part where two shapes overlap. |
| Difference | Cuts the right input (B) out of the left input (A). |

You can connect the output of one operation to another operation to build more complex models. 
Both inputs of an operation node must be connected for its result to appear.

Each card has controls to adjust its position, size, rotation and color where applicable. Operation cards can use either input's color or a custom color. Use the **Visible** checkbox to show or hide a result in the preview without deleting the card.

## 3. Workspace controls

| Action | Control |
| --- | --- |
| Add shapes or operations | Right-click the CSG tree |
| Select a card | Left-click a card |
| Select multiple cards | Shift-click cards, or drag a selection box over the canvas |
| Move cards | Drag their title bars; drag a selected card to move the selection together |
| Connect cards | Drag an output socket onto an operation's left or right input |
| Delete a card | Click the x at the top of the card |
| Delete selected cards | Right-click → **Remove selected** |
| Pan the CSG tree | Middle-mouse drag |
| Zoom the CSG tree | Scroll the mouse wheel |
| Copy / Paste | Ctrl+C / Ctrl+V (Cmd+C / Cmd+V on macOS) |
| Undo / Redo | Ctrl+Z / Ctrl+Y (Cmd+Z / Cmd+Y on macOS), or use the right-click menu |

### Reuse models as custom shapes

Custom shapes let you save a group of cards as a reusable building block. This keeps the interface of the CSG tree cleaner, as custom shape nodes would also compress the underlying building relationships.

1. Select at least two cards using Shift-click or a selection box.
2. Right-click the CSG tree and choose **Create custom shape...**.
3. Give the shape a name and confirm.
4. To reuse it, open the right-click menu again and select the saved custom shape by name.

Each new instance is an independent, editable copy. Use its **Position**, **Size**, **Rotation** and **Color** controls to change the whole shape. Click **Expand** to edit its individual cards and connections, then **Collapse** to return to a single card.

A custom shape's output can be connected to other operations just like a regular shape. To remove a saved template from the menu, click the x beside its name.

## 4. 3D preview and rendering styles

- **Rotate the view:** Left-click and drag in the 3D preview.
- **Zoom:** Scroll the mouse wheel over the preview.
- **Build Full Detail:** Rebuild the preview with more detail where needed. This may take longer for large or complex models, suitable for finalized rendering.

Right-click the 3D preview to access additional options:

| Option | Description |
| --- | --- |
| Enable pixel art | Applies a low-resolution pixel-art effect with simplified colors. |
| Enable texel splat | Applies an alternative pixel-art style designed to keep pixels more stable as you move the camera. (Not fully tested, for now) |
| Orbit 360° | Automatically rotates the view through a full turn. Choose Stop orbit to stop it. |

Only one pixel-art rendering mode is used at a time. To return to the normal 3D view, right-click and disable the active effect.

## 5. Save, open and export your work

Use the buttons in the top toolbar:

| Button | Description |
| --- | --- |
| **New** | Start a blank new workspace. |
| **Save** | Save the editable workspace as a JSON file, including its cards, connections, settings and custom shapes. |
| **Import** | Open a previously saved CSG JSON file, replacing the current workspace. |
| **Add** | Bring a saved CSG JSON file into the current workspace without replacing your existing model. |
| **Export OBJ** | Save the visible, completed model geometry as an OBJ file for use in other 3D applications, e.g. Blender |

## Resources

- [Unity Simple File Browser](https://github.com/yasirkula/UnitySimpleFileBrowser/tree/v1.7.8) by yasirkula: runtime file chooser, installed via the Unity Package Manager ([MIT license](https://github.com/yasirkula/UnitySimpleFileBrowser/blob/v1.7.8/LICENSE.txt)).
- TextMesh Pro Essential Resources: imported from the Unity UI package's `Package Resources/TMP Essential Resources.unitypackage` into [Assets/TextMesh Pro](<Assets/TextMesh Pro>). The file browser uses these text assets.
- Liberation Sans: font included with the TextMesh Pro resources, under the [SIL Open Font License 1.1](<Assets/TextMesh Pro/Fonts/LiberationSans - OFL.txt>).
