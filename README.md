<p align="center">
  <img src="icon.png" alt="ColorDials logo" width="128">
</p>

<h1 align="center">ColorDials for LoupixDeck</h1>

<p align="center">
  <a href="https://github.com/Vencite/LoupixDeck.Plugin.ColorDials/releases"><img src="https://img.shields.io/github/v/release/Vencite/LoupixDeck.Plugin.ColorDials?style=flat-square&label=version&color=4d6bff" alt="Latest version"></a>
  <a href="https://github.com/RadiatorTwo/LoupixDeck"><img src="https://img.shields.io/badge/LoupixDeck-1.72%2B-2a2a32?style=flat-square" alt="LoupixDeck 1.72 or later"></a>
  <img src="https://img.shields.io/badge/platform-Windows-2a2a32?style=flat-square" alt="Windows">
  <a href="https://github.com/Vencite/LoupixDeck.Plugin.ColorDials/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Vencite/LoupixDeck.Plugin.ColorDials/ci.yml?branch=main&style=flat-square&label=CI" alt="CI status"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-2a2a32?style=flat-square" alt="MIT license"></a>
</p>

Grade in **DaVinci Resolve** and edit photos in **Capture One** with the dials of your Loupedeck.

Turn a dial and the control moves. Press it and the control resets. The deck shows the values, so you can keep your eyes on the picture.

![The deck while Lift, Gamma, Gain and Contrast are turned](docs/images/color-wheels.webp)

ColorDials is a plugin for [LoupixDeck](https://github.com/RadiatorTwo/LoupixDeck). It talks to both applications directly, as a control panel. It doesn't move your mouse, press keyboard shortcuts or need another program.

**Jump to:** [DaVinci Resolve](#davinci-resolve) · [Capture One](#capture-one) · [Ready-made profiles](#ready-made-profiles) · [Build your layout](#build-your-layout) · [Something doesn't work?](#something-doesnt-work)

## What you need

- Windows
- LoupixDeck 1.72.0 or later
- DaVinci Resolve or Capture One
- Tangent Hub and Nudge closed, because they use the same connection

## Install

Download the ZIP from [Releases](https://github.com/Vencite/LoupixDeck.Plugin.ColorDials/releases) and install it in LoupixDeck's Plugins window. Then turn ColorDials on for your deck and follow the setup steps for your application below.

You can start from a [ready-made profile](#ready-made-profiles) or [build your own layout](#build-your-layout).

---

## DaVinci Resolve

### Set it up

1. In Resolve, open **Preferences > System > Control Panels**.
2. Choose **Tangent Devices Element**, save, and restart Resolve.
3. For the Edit page and the tone curve, also set **Preferences > System > General > External scripting using** to **Local**. This part needs DaVinci Resolve Studio.

### Color wheels

Lift, Gamma, Gain and Offset each have a dial for the level. Two more dials move the color of Lift, Gamma and Gain. The wheel tiles show where the color dot is, and the **Tone Curve** tile shows what your whole grade does from black to white.

If you turn Gamma while Resolve shows Curves, Resolve goes back to the wheels.

### Log wheels

![Log wheels on the deck](docs/images/log.png)

Shadow, Midtone and Highlight, each with its color. In the Log palette you also get Low Range and High Range.

### Windows, Qualifier, Curves and the other palettes

![The Power Windows palette on the deck](docs/images/windows.png)

**Palette Dials** and **Palette Buttons** change with the palette you open. Open Power Windows and they become Size, Pan and Track Forward. Open Qualifier and they become the qualifier controls. You set them up once.

If a palette has more than six dials, tap the strip beside the dials to switch to the rest.

### Edit page

![Edit page dials and markers on the deck](docs/images/edit.png)

Zoom, position, rotation, opacity and crop for the selected clip. You can also jog by frame, jump between cuts or markers, and add markers in any color.

### Everything for Resolve

| Folder | What is in it |
| --- | --- |
| Color Wheels | Lift, Gamma, Gain and Offset, their color, the wheel tiles and the tone curve |
| Primaries | Contrast, pivot, saturation, temperature, tint and the other single controls |
| Log Wheels | Shadow, Midtone and Highlight, their color and wheel tiles |
| Open Palette | Buttons that open a palette, and one that goes back to the last palette |
| Palette Buttons, Palette Dials | The controls that change with the open palette |
| Nodes and Stills | Add, switch and turn off nodes, grab stills, undo |
| Edit Page | Clip controls, jog, cuts, markers and a tile with the name of the clip |
| Timeline Markers, Clip Markers | One button for each color. Clip markers move with the clip |

### Good to know

- Resolve shows some values only while their palette is open. If you work in Curves, the Lift, Gamma and Gain values are empty until you go back.
- A Log wheel has no level number in Resolve. The dial shows the average of red, green and blue.
- The tone curve is for the whole clip, not only the current node. Windows and qualifiers are not in it.
- Clip markers need a clip without a speed or frame rate change.
- HDR wheels, OFX and separate red, green and blue dials for Lift, Gamma and Gain are not available.

---

## Capture One

![Capture One dials and buttons on the deck](docs/images/capture-one.webp)

### Set it up

1. In Capture One, open **Edit > Preferences > General > Tangent Integration**.
2. Turn on **Enable Tangent device support** and restart Capture One.

### Everything for Capture One

| Folder | What is in it |
| --- | --- |
| Exposure and Color | Exposure, contrast, brightness, saturation, white balance, highlight, shadow, white, black, clarity, structure and vignette |
| Color Balance | Master, shadow, midtone and highlight |
| Sharpening, Noise and Grain | All sliders of these three tools |
| Layer and Zoom | Layer opacity and zoom |
| Actions | Previous and next photo, before/after, crop, zoom to fit, auto adjust, copy, apply, reset and redo |

**Auto Adjust**, **Apply** and **Reset** are orange, because they change the settings of your photo right away.

### Good to know

- The dials work only while Capture One is the window in front.

---

## Ready-made profiles

Don't want to start from zero? Take a finished profile and change what you like.

| Download | What you get |
| --- | --- |
| [**DaVinci Resolve**](https://github.com/Vencite/LoupixDeck.Plugin.ColorDials/raw/main/profiles/ColorDials-DaVinci-Resolve.loupixprofile) | Three workspaces: **Wheels**, **Color** and **Edit**. Buttons 1, 2 and 3 below the screen open them. |
| [**Capture One**](https://github.com/Vencite/LoupixDeck.Plugin.ColorDials/raw/main/profiles/ColorDials-Capture-One.loupixprofile) | The layout from the picture above. Button 2 opens a page where you choose what the dials do. |

1. Install ColorDials and turn it on for your deck.
2. In LoupixDeck, open **Settings > Profiles & Workspaces** and choose **Import > Import package…**
3. Pick the file, look at the preview and import it as a copy. Your own profiles stay as they are.

The profiles are made on a Razer Stream Controller, which has the same layout as the Loupedeck Live. On other decks LoupixDeck warns you, and some controls may not fit.

## Build your layout

All actions are in the **ColorDials** group, with a folder for each application.

1. **Drag an action to a dial.** Turning and pressing are set up together.
2. **Turn on the icons beside the dials.** Set the side strip of the dial page to **Plugin** and choose **ColorDials**. Do this once for each dial page.
3. **Drag actions to the touch keys.** They bring their own icon, color and name.

One workspace for each application is a good start. For Resolve, try three pages:

- **Wheels:** Lift, Gamma, Gain, Offset, Contrast and Pivot on the dials. Wheel tiles, nodes and undo on the keys.
- **Palettes:** Palette Dial 1 to 6 on the dials and Palette Button 1 to 11 on the keys. Keep the last key for the way back.
- **Edit:** Zoom, Position X and Y, Rotation, Opacity and Frame Jog on the dials. Markers on the keys.

A key can do two things. For example, it can open Power Windows in Resolve and go to your palette page on the deck.

**Fine Adjust** makes every dial move in small steps. Press it again for normal steps. You can set the sensitivity of the dials in the plugin settings.

## Something doesn't work?

- **Nothing happens when I turn a dial.** Open the plugin settings and check if the application is connected. If not, close Tangent Hub and Nudge, and check the setup steps above.
- **A dial shows no value.** Open Color Wheels, Color Bars or Log Wheels in Resolve. The LoupixDeck log says which values the plugin finds.
- **The Edit page dials do nothing.** Check that external scripting is set to **Local**, and that one video clip is selected or under the playhead. The **Clip Info** tile shows which clip is used and if its track is locked.
- **A palette tile says "Open a palette".** Open one in Resolve, or use a button from **Open Palette**. Primary has no palette buttons.

## Thanks to Nudge

[Nudge](https://github.com/nothing-complex/nudge) showed how much is possible with these connections, and it was a big inspiration for ColorDials. It gives Tangent Element panels custom layouts for Resolve and Capture One, with live values on their displays. If you have Tangent panels, try it. ColorDials is a separate project and contains no code from Nudge.

## License

See [LICENSE](LICENSE). The icons are our own or from [Material Design Icons](https://pictogrammers.com/library/mdi/) (Apache 2.0).

ColorDials is not affiliated with or endorsed by Blackmagic Design, Capture One or Tangent Wave. The pictures show example values and are drawn with the plugin's own code.
